// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.Core.Net;

namespace Stratos.Plugin.JellyfinCompat.Auth;

/// <summary>
/// The authentication scheme of the Jellyfin-compatible routes (AUTH-04.8, JFC-02): the app's opaque token, in any of
/// Jellyfin's forms, checked by <see cref="CompatTokenValidator"/>. The native API never uses this scheme, so a compat
/// token opens nothing there; and a native access token is no compat token.
/// </summary>
/// <param name="options">The scheme's options.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
internal sealed class CompatAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>The name of the scheme.</summary>
    public const string SchemeName = "JellyfinCompat";

    /// <summary>The name of the authorization policy that requires a signed-in Jellyfin app.</summary>
    public const string Policy = "jellyfinCompatSignedIn";

    /// <inheritdoc/>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (CompatCredentials.ReadToken(Request) is not { } token)
        {
            return AuthenticateResult.NoResult();
        }

        var result = await Context.RequestServices.GetRequiredService<CompatTokenValidator>().ValidateAsync(token, Context.Features.Get<CallerOrigin>() ?? CallerOrigin.Unknown, Context.RequestAborted);
        if (result.IsFailure)
        {
            // The reason is generic on purpose; the token itself is never logged.
            return AuthenticateResult.Fail(result.Error.Code);
        }

        var grant = result.Value;
        Claim[] claims =
        [
            new(CompatClaims.Account, grant.AccountId.ToString("D")),
            new(CompatClaims.Profile, grant.ProfileId.ToString("D")),
            new(CompatClaims.ProfileName, grant.ProfileName),
            new(CompatClaims.Role, JsonNamingPolicy.CamelCase.ConvertName(grant.Role.ToString())),
            new(CompatClaims.SignIn, grant.SignInId.ToString("D")),
        ];
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, CompatClaims.ProfileName, CompatClaims.Role)), SchemeName));
    }

    /// <inheritdoc/>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // Jellyfin answers an unauthenticated request with an empty 401, not with Stratos' Problem Details (GAPS #37).
        SkipStatusCodePages(Context);
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        SkipStatusCodePages(Context);
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    /// <summary>Keeps the host's status-code pages from turning an empty Jellyfin-style answer into Problem Details.</summary>
    /// <param name="context">The request.</param>
    internal static void SkipStatusCodePages(HttpContext context)
    {
        if (context.Features.Get<IStatusCodePagesFeature>() is { } pages)
        {
            pages.Enabled = false;
        }
    }
}
