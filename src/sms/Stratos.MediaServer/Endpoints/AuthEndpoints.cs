// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/auth</c>: sign-in, token refresh, and sign-out (AUTH-04, DECISIONS.md D-16).</summary>
internal static partial class AuthEndpoints
{
    /// <summary>Maps the auth endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");
        auth.MapPost("/sign-in", SignInAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Sign in")
            .WithDescription("Signs a device in with the account's e-mail address and password. Returns an access token (15 minutes) and a refresh token. The answer never says which part was wrong.")
            .Produces<TokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Refresh the tokens")
            .WithDescription("Exchanges a refresh token for a new access token and a new refresh token. A refresh token works once; shown again after 30 seconds, it ends the whole sign-in. The browser build sends `X-Stratos-Client: web` on sign-in and refresh: the token then travels in an HttpOnly cookie (path /api/v1/auth) instead of the body.")
            .Produces<TokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/profile", SwitchProfileAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Choose the profile")
            .WithDescription("Chooses a profile of the signed-in account on this device, with its PIN where it has one, and returns an access token for it. Five wrong PINs in a row lock PIN entry for 15 minutes. At an app start a device set to start in the profile sends its `startToken` (from `PUT /auth/start-profile`) instead of the PIN; a token that no longer counts is answered as `pin.incorrect`.")
            .Produces<TokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPut("/start-profile", IssueStartProfileTokenAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Start in this profile on this device")
            .WithDescription("Makes a profile the one this device starts in without asking (PROF-11). The PIN is checked once (wrong PINs count toward the lock); the answer is a start token bound to this device's sign-in and the profile, which the device keeps instead of the PIN and sends as `startToken` to `POST /auth/profile`. It ends with the sign-in, when the profile's PIN or account-admin right changes, and when the setting is turned off. A device has one start profile: this replaces another.")
            .Produces<StartProfileTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapDelete("/start-profile", ClearStartProfileTokenAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Stop starting in a profile on this device")
            .WithDescription("Turns \"start in this profile\" off for this device: its start token stops working. No PIN needed.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/password", ChangePasswordAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Change the password")
            .WithDescription("Changes the signed-in account's password; the current one is needed. Every other sign-in of the account ends; this one stays.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        auth.MapPost("/sign-out", SignOutAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Sign out")
            .WithDescription("Ends the caller's sign-in: its refresh token stops working, and its access tokens at once. A cookie-mode request (X-Stratos-Client: web) without a valid access token ends the sign-in its refresh cookie names and deletes the cookie; any other request without one is a 401.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapDeviceSignInEndpoints();
        return api;
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        HttpContext context,
        SignInHandler handler,
        SignInThrottle throttle,
        IAccessTokenIssuer issuer,
        IOptions<AdminListenerOptions> admin,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var cookieMode = RefreshCookie.IsRequested(context, admin.Value);
        if (cookieMode && RefreshCookie.IsCrossSite(context))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        // The real client's address behind a trusted proxy (NET1-01), and whether it is on the home network (NET1-04).
        var caller = RequestOrigin.GetCaller(context);
        var result = await handler.HandleAsync(request, caller, cancellationToken);
        if (result.IsFailure && result.Error == AuthErrors.TooManyAttempts)
        {
            var wait = throttle.RetryAfter(request.Email ?? string.Empty, caller.Address, !caller.IsLocalNetwork);
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (result.IsFailure && result.Error == AuthErrors.RemoteSignInNotAllowed)
        {
            // The caller gets the answer of a wrong password; the owner finds the reason in the log.
            LogRemoteSignInRefused(loggers.CreateLogger(typeof(AuthEndpoints)));
            return ProblemResult.From(AuthErrors.InvalidCredentials);
        }

        return Tokens(context, result, issuer, secondFactor: false, cookieMode);
    }

    // A refresh never carries the second factor over (ADMNET-01g.4): only the sign-in that passed it gets amr=otp.
    // In cookie mode (the browser build, AUTH-WEB-01) the token comes from the HttpOnly cookie, the new one goes back in it, and a rejected one deletes it.
    private static async Task<IResult> RefreshAsync(RefreshRequest request, HttpContext context, RefreshHandler handler, IAccessTokenIssuer issuer, IOptions<AdminListenerOptions> admin, CancellationToken cancellationToken)
    {
        var cookieMode = RefreshCookie.IsRequested(context, admin.Value);
        if (cookieMode && RefreshCookie.IsCrossSite(context))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var token = request.RefreshToken ?? (cookieMode ? RefreshCookie.Read(context) : null);
        var result = await handler.HandleAsync(token, RequestOrigin.GetCaller(context), cancellationToken);
        if (cookieMode && result.IsFailure)
        {
            RefreshCookie.Delete(context);
        }

        return Tokens(context, result, issuer, secondFactor: false, cookieMode);
    }

    [LoggerMessage(EventId = 40, Level = LogLevel.Warning, Message = "A correct sign-in was refused: the account may sign in only on the home network (Stratos:Security:RemoteSignIn).")]
    private static partial void LogRemoteSignInRefused(ILogger logger);

    private static async Task<IResult> SwitchProfileAsync(
        SwitchProfileRequest request,
        ClaimsPrincipal user,
        HttpContext context,
        SwitchProfileHandler handler,
        IAccessTokenIssuer issuer,
        CancellationToken cancellationToken)
    {
        if (!TryReadSignIn(user, out var accountId, out var signInId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return (await handler.HandleAsync(accountId, signInId, request, cancellationToken)).ToHttpResult(choice =>
        {
            context.Response.Headers.CacheControl = "no-store";
            // A profile switch never carries the second factor over (ADMNET-01g.4).
            var access = issuer.Issue(new AccessTokenRequest(choice.AccountId, choice.ProfileId, choice.Role, choice.SignInId, SecondFactor: false));
            return Results.Ok(new TokenResponse(access.Token, access.ExpiresAt, choice.AccountId, choice.Role, choice.ProfileId));
        });
    }

    private static async Task<IResult> IssueStartProfileTokenAsync(
        StartProfileRequest request,
        ClaimsPrincipal user,
        HttpContext context,
        IssueStartProfileTokenHandler handler,
        CancellationToken cancellationToken)
    {
        if (!TryReadSignIn(user, out var accountId, out var signInId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return (await handler.HandleAsync(accountId, signInId, request, cancellationToken)).ToHttpResult(token =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new StartProfileTokenResponse(token));
        });
    }

    private static async Task<IResult> ClearStartProfileTokenAsync(ClaimsPrincipal user, ClearStartProfileTokenHandler handler, CancellationToken cancellationToken)
    {
        if (!TryReadSignIn(user, out _, out var signInId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        await handler.HandleAsync(signInId, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePasswordAsync(ClaimsPrincipal user, ChangePasswordRequest request, ChangePasswordHandler handler, CancellationToken cancellationToken) =>
        TryReadSignIn(user, out var accountId, out var signInId)
            ? (await handler.HandleAsync(accountId, request, signInId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> SignOutAsync(
        ClaimsPrincipal user,
        HttpContext context,
        SignOutHandler handler,
        ISignInStore signIns,
        RevokedSignIns revoked,
        IOptions<AdminListenerOptions> admin,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var cookieMode = RefreshCookie.IsRequested(context, admin.Value);
        if (cookieMode && RefreshCookie.IsCrossSite(context))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!TryReadSignIn(user, out var accountId, out var signInId))
        {
            // No valid access token: a browser whose access token expired can still sign out by its cookie (AUTH-WEB-01).
            if (cookieMode && RefreshCookie.Read(context) is { Length: > 0 and <= RefreshTokenSecret.MaxLength } cookie)
            {
                RefreshCookie.Delete(context);
                if (await signIns.FindAsync(RefreshTokenSecret.Hash(cookie), cancellationToken) is { } found)
                {
                    await signIns.RevokeAsync(found.SignIn.Id, time.GetUtcNow(), cancellationToken);
                    revoked.Add(found.SignIn.Id);
                }

                return Results.NoContent();
            }

            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        // The browser's cookie goes with the sign-in, whatever the request asked for.
        if (context.Request.Cookies.ContainsKey(RefreshCookie.Name))
        {
            RefreshCookie.Delete(context);
        }

        return (await handler.HandleAsync(accountId, signInId, cancellationToken)).ToHttpResult();
    }

    /// <summary>Reads the account and the sign-in from the caller's access token.</summary>
    /// <param name="user">The authenticated caller.</param>
    /// <param name="accountId">The account (<c>sub</c>).</param>
    /// <param name="signInId">The sign-in (<c>sid</c>).</param>
    /// <returns><c>true</c> when both are there.</returns>
    internal static bool TryReadSignIn(ClaimsPrincipal user, out Guid accountId, out Guid signInId)
    {
        signInId = Guid.Empty;
        return Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out accountId)
            && Guid.TryParse(user.FindFirstValue(StratosClaims.Session), out signInId);
    }

    /// <summary>Turns a sign-in grant into the token answer, never cached on the way.</summary>
    /// <param name="context">The request.</param>
    /// <param name="result">The grant, or the error to answer.</param>
    /// <param name="issuer">Issues the access token.</param>
    /// <param name="secondFactor">Whether the sign-in passed the second factor (the access token's <c>amr</c>).</param>
    /// <param name="cookieMode">Whether the refresh token goes into the HttpOnly cookie instead of the body (<see cref="RefreshCookie"/>).</param>
    /// <returns>200 with <see cref="TokenResponse"/>, or the error as Problem Details.</returns>
    internal static IResult Tokens(HttpContext context, Stratos.Core.Results.Result<SignInGrant> result, IAccessTokenIssuer issuer, bool secondFactor, bool cookieMode = false) =>
        result.ToHttpResult(grant =>
        {
            // Tokens must never land in a cache on the way.
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            var access = issuer.Issue(new AccessTokenRequest(grant.AccountId, grant.ProfileId, grant.Role, grant.SignInId, secondFactor));
            if (cookieMode)
            {
                RefreshCookie.Set(context, grant);
                return Results.Ok(new TokenResponse(access.Token, access.ExpiresAt, grant.AccountId, grant.Role, grant.ProfileId));
            }

            return Results.Ok(new TokenResponse(access.Token, access.ExpiresAt, grant.AccountId, grant.Role, grant.ProfileId, grant.RefreshToken, grant.RefreshTokenExpiresAt));
        });
}
