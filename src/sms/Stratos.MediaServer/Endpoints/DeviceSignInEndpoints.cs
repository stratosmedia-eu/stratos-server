// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Auth.DeviceSignIns.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/auth/device</c>: a TV signs in with a code that a signed-in phone or browser approves (AUTH-07,
/// DECISIONS.md D-42, in the shape of RFC 8628).
/// </summary>
internal static class DeviceSignInEndpoints
{
    /// <summary>Maps the device sign-in endpoints below <paramref name="auth"/>.</summary>
    /// <param name="auth">The <c>/api/v1/auth</c> group.</param>
    /// <returns><paramref name="auth"/>, for chaining.</returns>
    public static RouteGroupBuilder MapDeviceSignInEndpoints(this RouteGroupBuilder auth)
    {
        auth.MapPost("/device", Start)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Start a device sign-in")
            .WithDescription("A TV asks to be signed in by a phone or computer that is already signed in. Returns a device code to poll with (secret: never shown, never in a URL or a QR code), a user code to show (XXXX-XXXX, also as a QR of the stratos://device-sign-in link), when both expire (5 minutes), and the poll interval. At most five open requests per address.")
            .Produces<DeviceSignInStartResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // Not the auth rate limit: a TV polls every five seconds for up to five minutes, and the interval is enforced per
        // request (slowDown). A generous limit per address (device-poll) stops a flood of guessed device codes.
        auth.MapPost("/device/token", PollAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.DevicePoll)
            .WithSummary("Poll a device sign-in")
            .WithDescription("The TV polls with its device code. Answers the tokens once a signed-in app approved (one use), or Problem Details with the code deviceSignIn.authorizationPending (400: poll again after the interval), deviceSignIn.slowDown (429: add five seconds to the interval), deviceSignIn.accessDenied (403: stop) or deviceSignIn.expiredToken (400: start again).")
            .Produces<TokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/device/check", CheckAsync)
            .RequireAuthorization(AuthPolicies.AccountAdmin)
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Look at a waiting device")
            .WithDescription("An account admin (a profile that manages the account, or the server admin) sends the user code a TV shows and gets the device's name and app, so the person sees what they approve, and whether approving needs the authenticator code. Wrong codes are slowed down like wrong passwords.")
            .Produces<DeviceSignInPendingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        auth.MapPost("/device/approve", ApproveAsync)
            .RequireAuthorization(AuthPolicies.AccountAdmin)
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Approve or refuse a waiting device")
            .WithDescription("Signs the waiting device in to the caller's account, or refuses it; only an account admin may (a TV gets an account-wide sign-in). When the account has an authenticator app, approving needs its current code (an existing sign-in alone is not enough); refusing never does. A code works once.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        return auth;
    }

    private static IResult Start(DeviceSignInStartRequest request, HttpContext context, StartDeviceSignInHandler handler) =>
        handler.Handle(request, RequestOrigin.GetCaller(context)).ToHttpResult(started =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new DeviceSignInStartResponse(
                started.DeviceCode,
                DeviceUserCode.Format(started.UserCode),
                started.ExpiresAt,
                (long)started.Interval.TotalMilliseconds));
        });

    private static async Task<IResult> PollAsync(DeviceSignInTokenRequest request, HttpContext context, PollDeviceSignInHandler handler, IAccessTokenIssuer issuer, CancellationToken cancellationToken) =>
        AuthEndpoints.Tokens(context, await handler.HandleAsync(request.DeviceCode, RequestOrigin.GetCaller(context), cancellationToken), issuer, secondFactor: false);

    private static async Task<IResult> CheckAsync(DeviceSignInCheckRequest request, ClaimsPrincipal user, HttpContext context, ApproveDeviceSignInHandler handler, CancellationToken cancellationToken) =>
        TryReadAccount(user, out var accountId)
            ? (await handler.CheckAsync(accountId, request.UserCode, RequestOrigin.GetCaller(context), cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> ApproveAsync(DeviceSignInApprovalRequest request, ClaimsPrincipal user, HttpContext context, ApproveDeviceSignInHandler handler, CancellationToken cancellationToken) =>
        TryReadAccount(user, out var accountId)
            ? (await handler.HandleAsync(accountId, request, RequestOrigin.GetCaller(context), cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static bool TryReadAccount(ClaimsPrincipal user, out Guid accountId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), CultureInfo.InvariantCulture, out accountId);
}
