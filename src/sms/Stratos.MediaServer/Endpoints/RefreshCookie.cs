// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth.SignIns;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Security;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// The HttpOnly refresh cookie of the browser build at <c>/web</c> (AUTH-WEB-01). A page script cannot read the cookie, so
/// the refresh token survives a reload without ever being in web storage (security.md "Client secure store").
/// </summary>
/// <remarks>
/// <para>
/// <b>Cookie mode</b> is asked for by the request: it carries <see cref="ClientHeader"/> with the value
/// <see cref="ClientHeaderValue"/>. Only then does the server set, read or delete the cookie, and then it keeps the token
/// out of the JSON body. The administration port never uses it (D-37: the admin app keeps its token in memory).
/// </para>
/// <para>
/// <b>Why that is enough against CSRF.</b> The cookie is <c>SameSite=Strict</c>, so a browser never sends it on a request
/// that starts from another site. Cookie mode also needs the custom header, which a cross-site page can only add through a
/// CORS preflight, and the server allows no foreign origin. A refresh that arrives without the header is not read from the
/// cookie at all. What a forged request could do is limited anyway: the answer holds the new access token, which the
/// attacker's page cannot read from a cross-origin response.
/// </para>
/// <para>The cookie is scoped to <c>/api/v1/auth</c>, so it travels to no other route.</para>
/// </remarks>
internal static class RefreshCookie
{
    /// <summary>The cookie's name.</summary>
    public const string Name = "stratos_refresh";

    /// <summary>The header a browser client sends to ask for cookie mode.</summary>
    public const string ClientHeader = "X-Stratos-Client";

    /// <summary>The header's value.</summary>
    public const string ClientHeaderValue = "web";

    private const string CookiePath = "/api/v1/auth";

    /// <summary>Tells whether a request is in cookie mode.</summary>
    /// <param name="context">The request.</param>
    /// <param name="admin">The administration options (the port that never uses cookies).</param>
    /// <returns><c>true</c> when the client asked for it and the request is not on the administration port.</returns>
    public static bool IsRequested(HttpContext context, AdminListenerOptions admin)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(admin);
        return context.Request.Headers[ClientHeader] == ClientHeaderValue && context.Connection.LocalPort != admin.HttpPort;
    }

    /// <summary>
    /// Tells whether a cookie-mode request comes from another site (defence in depth next to <c>SameSite=Strict</c> and the
    /// custom header): <c>Sec-Fetch-Site</c> present and not <c>same-origin</c>, or an <c>Origin</c> whose host and port are not the
    /// request's own. The scheme is not compared, because behind a proxy outside the trusted ones it may differ.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><c>true</c> when the request must be refused.</returns>
    public static bool IsCrossSite(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var headers = context.Request.Headers;
        if (headers.TryGetValue("Sec-Fetch-Site", out var site) && site.Count > 0 && !string.Equals(site[0], "same-origin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (headers.TryGetValue("Origin", out var origin) && origin.Count > 0)
        {
            if (!Uri.TryCreate(origin[0], UriKind.Absolute, out var uri))
            {
                return true;
            }

            var own = context.Request.Host;
            var ownPort = own.Port ?? (uri.Scheme == Uri.UriSchemeHttps ? 443 : 80);
            return !string.Equals(uri.Host, own.Host, StringComparison.OrdinalIgnoreCase) || uri.Port != ownPort;
        }

        return false;
    }

    /// <summary>Reads the refresh token from the cookie.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The token, or <c>null</c> when the request has no cookie.</returns>
    public static string? Read(HttpContext context) =>
        context.Request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrEmpty(value) ? value : null;

    /// <summary>Sets the cookie with a new refresh token.</summary>
    /// <param name="context">The request (its scheme decides <c>Secure</c>).</param>
    /// <param name="grant">The grant holding the token and its expiry.</param>
    public static void Set(HttpContext context, SignInGrant grant)
    {
        var lifetime = grant.RefreshTokenExpiresAt - context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        context.Response.Cookies.Append(Name, grant.RefreshToken, Options(context, lifetime > TimeSpan.Zero ? lifetime : SignInLifetimes.RefreshToken));
    }

    /// <summary>Deletes the cookie (a rejected token, or a sign-out).</summary>
    /// <param name="context">The request.</param>
    public static void Delete(HttpContext context) =>
        context.Response.Cookies.Delete(Name, Options(context, null));

    /// <summary>
    /// Tells whether the cookie gets the <c>Secure</c> flag: the request is HTTPS (after the trusted proxies), or HTTPS is
    /// forced (<see cref="SecurityOptions.RedirectToHttps"/>) or configured on the server's own addresses. A TLS proxy outside
    /// the trusted proxies then still gets a Secure cookie.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><c>true</c> when the cookie is Secure.</returns>
    internal static bool IsSecure(HttpContext context)
    {
        if (context.Request.IsHttps || context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.RedirectToHttps)
        {
            return true;
        }

        return context.RequestServices.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses
            .Any(address => address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) == true;
    }

    private static CookieOptions Options(HttpContext context, TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = IsSecure(context),
        SameSite = SameSiteMode.Strict,
        Path = CookiePath,
        IsEssential = true,
        MaxAge = maxAge,
    };
}
