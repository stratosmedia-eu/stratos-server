// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.Core.Net;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Sign-in, users, and sessions on the Jellyfin-compatible API (JFC-02, DECISIONS.md D-04): a Stratos profile appears as a
/// Jellyfin user, a Stratos sign-in as a Jellyfin session.
/// </summary>
internal static class CompatUserEndpoints
{
    /// <summary>The host's rate-limit policy for everything that checks a secret (<c>RateLimitPolicies.Auth</c>).</summary>
    private const string AuthRateLimit = "auth";

    /// <summary>Maps the routes below the compat group.</summary>
    /// <param name="compat">The group of the compat routes.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        compat.MapPost("/Users/AuthenticateByName", AuthenticateByNameAsync).AllowAnonymous().RequireRateLimiting(AuthRateLimit);

        // Never a list of profiles to whoever asks: the apps then show their manual sign-in form.
        compat.MapGet("/Users/Public", () => Results.Json(Array.Empty<UserDto>(), CompatJson.Options)).AllowAnonymous();

        // Stratos has no Quick Connect yet (AUTH-07 brings phone approval); answered as a Jellyfin server with it switched off.
        compat.MapPost("/QuickConnect/Initiate", QuickConnectDisabled).AllowAnonymous();
        compat.MapGet("/QuickConnect/Connect", QuickConnectDisabled).AllowAnonymous();

        var signedIn = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        signedIn.MapGet("/Users/Me", GetMe);
        signedIn.MapGet("/Users/{userId:guid}", GetUser);
        signedIn.MapPost("/Sessions/Logout", LogoutAsync);
        signedIn.MapPost("/Sessions/Capabilities", () => Results.NoContent());
        signedIn.MapPost("/Sessions/Capabilities/Full", () => Results.NoContent());
        signedIn.MapGet("/System/Info", GetSystemInfo);
    }

    private static async Task<IResult> AuthenticateByNameAsync(HttpContext context, CompatSignInHandler handler, IServerDescription server, TimeProvider time)
    {
        AuthenticateUserByName? body;
        try
        {
            body = await JsonSerializer.DeserializeAsync<AuthenticateUserByName>(context.Request.Body, CompatJson.Options, context.RequestAborted);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        var device = CompatCredentials.ReadDevice(context.Request);
        // The host's classification of the caller (NET1-04); a request it has not seen counts as remote.
        var caller = context.Features.Get<CallerOrigin>() ?? CallerOrigin.Unknown;
        var result = await handler.HandleAsync(body?.Username, body?.Pw, device, caller, context.RequestAborted);
        if (result.IsFailure)
        {
            return result.Error == AuthErrors.TooManyAttempts ? Results.StatusCode(StatusCodes.Status429TooManyRequests)
                : result.Error == SignInErrors.DeviceInvalid ? Results.BadRequest()
                : Results.Unauthorized();
        }

        var grant = result.Value;
        context.Response.Headers.CacheControl = "no-store";
        var serverId = server.Id.ToString("N", CultureInfo.InvariantCulture);
        var session = new SessionInfoDto(
            grant.SignInId.ToString("N", CultureInfo.InvariantCulture),
            grant.ProfileId,
            grant.ProfileName,
            device.Client ?? string.Empty,
            device.DeviceId ?? string.Empty,
            device.Name ?? string.Empty,
            device.ClientVersion ?? string.Empty,
            serverId,
            time.GetUtcNow());
        return Results.Json(new AuthenticationResult(User(grant.ProfileId, grant.ProfileName, CompatAdminView.IsAllowed(context, grant.Role == Stratos.Sdk.UserRole.ServerAdmin), server), session, grant.Token!, serverId), CompatJson.Options);
    }

    private static IResult GetMe(HttpContext context, ClaimsPrincipal user, IServerDescription server) =>
        Results.Json(User(context, user, server), CompatJson.Options);

    // A signed-in app only ever sees its own user; anyone else's id is "not found", as for an id that does not exist.
    private static IResult GetUser(Guid userId, HttpContext context, ClaimsPrincipal user, IServerDescription server) =>
        Guid.TryParse(user.FindFirstValue(CompatClaims.Profile), out var profileId) && profileId == userId
            ? Results.Json(User(context, user, server), CompatJson.Options)
            : Results.NotFound();

    private static async Task<IResult> LogoutAsync(ClaimsPrincipal user, SignOutHandler handler, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(user.FindFirstValue(CompatClaims.Account), out var accountId) && Guid.TryParse(user.FindFirstValue(CompatClaims.SignIn), out var signInId))
        {
            await handler.HandleAsync(accountId, signInId, cancellationToken);
        }

        return Results.NoContent();
    }

    // Jellyfin gives the system information to administrators only; here only to a server admin on the home network (ADMNET-01g.1).
    private static IResult GetSystemInfo(HttpRequest request, ClaimsPrincipal user, IServerDescription server, IOptions<JellyfinCompatOptions> options) =>
        CompatAdminView.IsAllowed(request.HttpContext, user)
            ? Results.Json(
                new SystemInfo(
                    options.Value.PublishedUrl?.TrimEnd('/') ?? $"{request.Scheme}://{request.Host}",
                    server.Name,
                    JellyfinTarget.Version,
                    options.Value.ProductName,
                    server.Id,
                    options.Value.HttpPort),
                CompatJson.Options)
            : Results.StatusCode(StatusCodes.Status403Forbidden);

    private static IResult QuickConnectDisabled() =>
        Results.Json("Quick connect is disabled", CompatJson.Options, statusCode: StatusCodes.Status401Unauthorized);

    // The administrator flag follows the same rule as the admin answers (ADMNET-01h.1): an app outside the home network shows no admin menus that would then fail.
    private static UserDto User(HttpContext context, ClaimsPrincipal user, IServerDescription server) =>
        User(Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture), user.FindFirstValue(CompatClaims.ProfileName) ?? string.Empty, CompatAdminView.IsAllowed(context, user), server);

    private static UserDto User(Guid profileId, string name, bool isAdministrator, IServerDescription server) =>
        new(name, server.Id.ToString("N", CultureInfo.InvariantCulture), server.Name, profileId, new UserConfiguration(), new UserPolicy { IsAdministrator = isAdministrator });
}
