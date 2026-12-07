// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Localization;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Plugins;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Setup;

/// <summary>
/// The page a scanned setup QR code opens in a phone's browser (AUTH-08.4, DECISIONS.md D-16): <c>/setup</c> on the media
/// port, anonymous, only while the server has no account; afterwards the plain 404 of an unknown path (SEC-08.1).
/// </summary>
/// <remarks>
/// <para>
/// The link in the QR code (<see cref="SetupLink"/>) carries the server ID, its key and the setup code in the fragment, so the
/// request for this page holds none of them and the server never sees the code here. The page's own script reads the fragment,
/// removes it from the address bar and the history at once (<c>history.replaceState</c>), and builds the button that opens
/// Stratos Server Manager from it. All text comes from the server, HTML-encoded; the script only sets link targets,
/// the shown code (as text, never as markup) and which block is visible.
/// </para>
/// <para>
/// Nothing is loaded from anywhere (D-25): one inline style and one inline script, allowed by their hashes in a CSP that
/// allows nothing else, <c>Referrer-Policy: no-referrer</c>, and <c>Cache-Control: no-store</c>.
/// </para>
/// </remarks>
internal static class SetupLandingPage
{
    /// <summary>The ID of Stratos Server Manager on Android, for the intent link and the store page.</summary>
    internal const string AndroidPackage = "eu.stratosmedia.manager";

    /// <summary>The store page of Stratos Server Manager, linked only when <see cref="SetupPageOptions.StoreLinksEnabled"/> is on.</summary>
    internal const string StoreUrl = "https://play.google.com/store/apps/details?id=" + AndroidPackage;

    private const string Style =
        ":root{color-scheme:light dark}[hidden]{display:none!important}body{font:1.15rem/1.5 system-ui,sans-serif;margin:1.5rem auto;max-width:30rem;padding:0 1rem}"
        + "a.b{display:block;text-align:center;padding:.9rem 1rem;margin:.75rem 0;border-radius:.75rem;text-decoration:none;font-weight:600;background:#3b5bdb;color:#fff}"
        + "a.s{background:transparent;color:inherit;border:2px solid #8888}code{font-size:1.4rem;letter-spacing:.08em}";

    // Plain ES5 for older phone browsers. Values from the fragment are checked against the link's own rules (SetupLink, version 1)
    // before they are used, and only ever go into link targets (encoded where they are not already URL-safe) or textContent.
    private const string Script =
        "(function(){var d=document,h=location.hash.slice(1);"
        + "if(location.hash){history.replaceState(null,'',location.pathname);}"
        + "function show(id){var e=d.getElementById(id);if(e){e.hidden=false;}}"
        + "var f={},n=0,ok=h.length>0;"
        + "h.split('&').forEach(function(p){var i=p.indexOf('=');var k=i>0?p.slice(0,i):'';"
        + "if(!k||Object.prototype.hasOwnProperty.call(f,k)){ok=false;return;}f[k]=p.slice(i+1);n++;});"
        + "ok=ok&&n===4&&f.v==='1'"
        + "&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(f.server||'')"
        + "&&/^[A-Za-z0-9_-]{43}$/.test(f.key||'')"
        + "&&/^[A-HJ-NP-Z2-9]{12}$/.test(f.code||'');"
        + "if(!ok){show('bad');return;}"
        + "var frag='v=1&server='+f.server+'&key='+f.key+'&code='+f.code;"
        + "var addr=location.origin+location.pathname.replace(/\\/setup\\/?$/i,'');"
        + "var a=d.getElementById('app'),store=a.getAttribute('data-store');"
        + "var link='stratos://setup?address='+encodeURIComponent(addr)+'#'+frag;"
        + "if(store&&/Android/i.test(navigator.userAgent)){"
        + "link='intent://setup?address='+encodeURIComponent(addr)+'#Intent;scheme=stratos;package='+a.getAttribute('data-package')"
        + "+';S.eu.stratosmedia.setup='+encodeURIComponent(frag)+';S.browser_fallback_url='+encodeURIComponent(store)+';end';}"
        + "a.href=link;"
        + "var c=d.getElementById('code');if(c){c.textContent=f.code.slice(0,4)+'-'+f.code.slice(4,8)+'-'+f.code.slice(8);}"
        + "show('ok');})();";

    /// <summary>The page's Content-Security-Policy: nothing but its own inline style and script, by hash.</summary>
    internal static readonly string ContentSecurityPolicy =
        $"default-src 'none'; script-src '{Hash(Script)}'; style-src '{Hash(Style)}'; img-src 'none'; connect-src 'none'; "
        + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>Maps <c>GET /setup</c>.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapSetupLandingPage(this IEndpointRouteBuilder app)
    {
        app.MapMethods(SetupLink.Path, [HttpMethods.Get, HttpMethods.Head], ServeAsync).AllowAnonymous().ExcludeFromDescription();
        return app;
    }

    /// <summary>Renders the page.</summary>
    /// <param name="catalogue">The server's embedded language strings.</param>
    /// <param name="language">The selected language tag.</param>
    /// <param name="homeNetworkOnly">Whether the caller is outside the home network and remote setup is off: the page then only says so.</param>
    /// <param name="storeLinks">Whether to link to the store page.</param>
    /// <param name="browserSetup">Whether the server serves the setup wizard at <c>/admin</c>.</param>
    /// <returns>A small HTML document.</returns>
    internal static string Render(MessageCatalogue catalogue, string language, bool homeNetworkOnly, bool storeLinks, bool browserSetup)
    {
        string Text(string key) => WebUtility.HtmlEncode(catalogue.Find(language, key) ?? catalogue.Find(MessageCatalogue.Source, key) ?? key);

        var html = new StringBuilder(4096);
        html.Append("<!doctype html><html lang=\"").Append(WebUtility.HtmlEncode(language)).Append("\"><meta charset=utf-8>")
            .Append("<meta name=viewport content=\"width=device-width,initial-scale=1\"><meta name=referrer content=no-referrer><title>")
            .Append(Text("setupPage.title")).Append("</title><style>").Append(Style).Append("</style><main><h1>")
            .Append(Text("setupPage.title")).Append("</h1>");
        if (homeNetworkOnly)
        {
            // No script and no buttons: the setup API refuses this caller anyway (NET1-04).
            return html.Append("<p>").Append(Text("setupPage.homeNetworkOnly")).Append("</p></main></html>").ToString();
        }

        html.Append("<p>").Append(Text("setupPage.intro")).Append("</p>")
            .Append("<noscript><p>").Append(Text("setupPage.noScript")).Append("</p></noscript>")
            .Append("<div id=ok hidden><a id=app class=b href=\"#\" data-package=\"").Append(WebUtility.HtmlEncode(AndroidPackage)).Append('"');
        if (storeLinks)
        {
            html.Append(" data-store=\"").Append(WebUtility.HtmlEncode(StoreUrl)).Append('"');
        }

        html.Append('>').Append(Text("setupPage.openApp")).Append("</a>");
        if (storeLinks)
        {
            html.Append("<a class=\"b s\" rel=\"noreferrer noopener\" href=\"").Append(WebUtility.HtmlEncode(StoreUrl)).Append("\">")
                .Append(Text("setupPage.getApp")).Append("</a>");
        }

        if (browserSetup)
        {
            // Relative, so that a server behind a reverse proxy under a path (https://example.org/stratos/setup) keeps its prefix.
            html.Append("<a class=\"b s\" href=\"admin\">").Append(Text("setupPage.browser")).Append("</a>")
                .Append("<p>").Append(Text("setupPage.codeHint")).Append("<br><code id=code></code></p>");
        }

        return html.Append("</div><p id=bad hidden>").Append(Text("setupPage.badLink")).Append("</p></main><script>")
            .Append(Script).Append("</script></html>").ToString();
    }

    private static async Task ServeAsync(
        HttpContext context,
        SetupState setup,
        PluginCatalog plugins,
        IConfiguration configuration,
        IOptions<StratosOptions> stratos,
        IOptions<SecurityOptions> security,
        SetupPageOptions options,
        MessageCatalogue catalogue)
    {
        // The media port only (the administration port never matches this route, AdminListenerPolicy), and only before the setup.
        if (BuiltInPlugins.GetOwnPorts(plugins, configuration).Contains(context.Connection.LocalPort)
            || !await setup.IsRequiredAsync(context.RequestAborted).ConfigureAwait(false))
        {
            await PlainNotFound.WriteAsync(context).ConfigureAwait(false);
            return;
        }

        var homeNetworkOnly = !RequestOrigin.IsLocalNetwork(context) && !security.Value.AllowRemoteSetup;
        var language = RequestLanguage.Choose(context.Request.Headers.AcceptLanguage, catalogue.Languages);
        var page = Render(catalogue, language, homeNetworkOnly, options.StoreLinksEnabled, Directory.Exists(stratos.Value.AdminAppDir));

        var response = context.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
        response.Headers["Referrer-Policy"] = "no-referrer";
        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await response.WriteAsync(page, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static string Hash(string inline) => "sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(inline)));
}
