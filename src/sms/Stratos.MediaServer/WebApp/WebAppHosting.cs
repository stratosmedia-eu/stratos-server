// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminApp;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.WebApp;

/// <summary>
/// Serves the browser build of the Stratos TV web client (SMP-TV Web) at <c>/web</c> (TVW-08, D-44), as static files from the
/// same origin as the API, the way <c>/admin</c> is served.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Only while <c>Web:Enabled</c> is on, and never on the administration port (D-37). A missing build folder answers
/// 404 and is logged once.</item>
/// <item>Files under <c>assets/</c> carry a content hash in their name and are cached for a year (<c>immutable</c>); every
/// other file, <c>index.html</c> included, is revalidated on each visit.</item>
/// <item>A path without a file extension that is not a file is a route of the app and gets <c>index.html</c>. A path with an
/// extension that is not a file goes on to the rest of the pipeline, so the routes of the Jellyfin-compatible port
/// (<c>/web/manifest.json</c>) keep working, and ends in the server's plain 404 like any unknown path (SEC-08).</item>
/// <item>The page may load only from its own origin (CSP); nothing comes from a third-party host (D-25).</item>
/// <item>No sign-in is needed for the files: the app signs in through the API. Its refresh token stays in memory (security.md).</item>
/// </list>
/// </remarks>
internal static partial class WebAppHosting
{
    /// <summary>The path the client is served at.</summary>
    public const string PathPrefix = "/web";

    /// <summary>The folder of hashed files; everything in it may be cached for good.</summary>
    internal const string HashedFolder = "assets/";

    /// <summary>The cache rule for hashed files.</summary>
    internal const string Immutable = "public, max-age=31536000, immutable";

    // No inline script. 'unsafe-inline' for styles only: Solid sets style attributes. Media from the server's own origin or blob: (HLS).
    // connect-src is the page's own origin only (L4 of the 2026-10-31 audit): the page talks to the server that served it (REST and
    // the HLS playlists and segments, all same-origin), so a script injected into it cannot send the in-memory access token elsewhere.
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>Serves the web client at <see cref="PathPrefix"/>.</summary>
    /// <param name="app">The host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosWebApp(this WebApplication app)
    {
        if (!app.Services.GetRequiredService<WebOptions>().Enabled)
        {
            return app;
        }

        var directory = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value.WebAppDir;
        PhysicalFileProvider? files = Directory.Exists(directory) ? new PhysicalFileProvider(directory) : null;
        if (files is null)
        {
            LogNotInstalled(app.Logger, directory);
        }

        var admin = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>();
        app.Use(async (context, next) =>
        {
            if (context.Connection.LocalPort == admin.Value.HttpPort
                || !context.Request.Path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase, out var remaining))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            // A file name that is not in the build is not ours to answer: the compat port has /web/manifest.json.
            var relative = remaining.Value?.TrimStart('/') ?? string.Empty;
            if (files is null || (Path.HasExtension(relative) && !files.GetFileInfo(relative).Exists))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            context.Request.PathBase = context.Request.PathBase.Add(new PathString(PathPrefix));
            context.Request.Path = remaining;
            context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
            await AdminAppHosting.ServeAsync(context, files, CacheControlFor).ConfigureAwait(false);
        });
        return app;
    }

    private static string CacheControlFor(string path) =>
        path.StartsWith(HashedFolder, StringComparison.Ordinal) ? Immutable : "no-cache";

    [LoggerMessage(EventId = 91, Level = LogLevel.Warning,
        Message = "The web client is not installed: {Directory} does not exist, so /web answers 404. Set Stratos:WebAppDir to the browser build of SMP-TV Web, or Web:Enabled=false.")]
    private static partial void LogNotInstalled(ILogger logger, string directory);
}
