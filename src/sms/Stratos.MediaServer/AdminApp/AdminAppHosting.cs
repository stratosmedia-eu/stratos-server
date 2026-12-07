// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Setup;

namespace Stratos.MediaServer.AdminApp;

/// <summary>
/// Serves the WebAssembly build of Stratos Server Manager at <c>/admin</c>, from the same origin as the API, so the
/// first-run wizard works from any browser on a headless server (SSM-01.2, findings of SPK-04).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The publish output carries <c>.br</c> and <c>.gz</c> next to each file; the matching one is sent with
/// <c>Content-Encoding</c> and <c>Vary: Accept-Encoding</c> (about 11 MB instead of 52 MB on a first visit).</item>
/// <item>A path without a file extension that is not a file is a route of the app: it gets <c>index.html</c>.</item>
/// <item>Every file is revalidated on each visit (<c>no-cache</c>) and answered with 304 when unchanged (ETag and
/// Last-Modified). Not "immutable": Uno's <c>package_*</c> folder keeps its name across publishes while its
/// <c>uno-config.js</c> points at newly fingerprinted runtime files, so a cached copy would load a runtime that is gone.</item>
/// <item>No authentication: the files are public, the app signs in through the API. Not behind the setup gate either,
/// because the first-run wizard is part of the app.</item>
/// <item>Where it answers (DECISIONS.md D-37, ADMNET-01c): while the server waits for its first-run setup, on every
/// port, so the wizard starts in a browser on a headless server; after that only on the administration port and only
/// when <c>Stratos:Admin:WebAppEnabled</c> is set in the configuration. Everywhere else <c>/admin</c> answers 404.</item>
/// </list>
/// </remarks>
internal static partial class AdminAppHosting
{
    /// <summary>The path the app is served at.</summary>
    public const string PathPrefix = "/admin";

    private const string IndexFile = "index.html";
    private const string Revalidate = "no-cache";

    private static readonly FileExtensionContentTypeProvider ContentTypes = CreateContentTypes();

    /// <summary>Serves the admin app at <see cref="PathPrefix"/>. A missing app folder answers 404 and is logged once.</summary>
    /// <param name="app">The host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosAdminApp(this WebApplication app)
    {
        var directory = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value.AdminAppDir;
        IFileProvider? files = Directory.Exists(directory) ? new PhysicalFileProvider(directory) : null;
        if (files is null)
        {
            LogNotInstalled(app.Logger, directory);
        }

        var admin = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>();
        var setup = app.Services.GetRequiredService<SetupState>();
        var adminPath = app.Services.GetRequiredService<AdminPath>();
        var migrations = app.Services.GetRequiredService<Stratos.MediaServer.Health.MigrationState>();
        app.Use(async (context, next) =>
        {
            // While the setup is open the well-known /admin serves the wizard; afterwards only the path the admin chose (SEC-08.4).
            // A server set up before the choice existed has none and keeps /admin until one is chosen.
            // Only the administration port and /admin can hold the door: any other request goes on without asking the database.
            var onAdminPort = context.Connection.LocalPort == admin.Value.HttpPort;
            if (!onAdminPort && !context.Request.Path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var required = await setup.IsRequiredAsync(context.RequestAborted).ConfigureAwait(false);
            if (!required && !onAdminPort)
            {
                // After the setup the door exists on the administration port only, so it can never shadow a route of the media port.
                await next(context).ConfigureAwait(false);
                return;
            }

            var prefix = required || !migrations.IsCompleted ? PathPrefix : "/" + (await adminPath.GetAsync(context.RequestAborted).ConfigureAwait(false) ?? PathPrefix.TrimStart('/'));
            if (!context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase, out var remaining))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            context.Request.PathBase = context.Request.PathBase.Add(new PathString(prefix));
            context.Request.Path = remaining;
            if (!await IsOpenAsync(context, admin.Value, required).ConfigureAwait(false))
            {
                await PlainNotFound.WriteAsync(context).ConfigureAwait(false);
                return;
            }

            await ServeAsync(context, files).ConfigureAwait(false);
        });
        return app;
    }

    // On the administration port a caller from outside the home network gets the app only with the two locks that need no
    // sign-in (the configuration's AllowRemote and the admin app's switch); the files are public, so the third lock (a server
    // admin with a second factor) stays with RemoteAdminCheck on the API (ADMNET-01g.3). Without them it is 404, as for any
    // other path there.
    private static async ValueTask<bool> IsOpenAsync(HttpContext context, AdminListenerOptions admin, bool setupRequired)
    {
        if (setupRequired)
        {
            return true;
        }

        if (!admin.WebAppEnabled || context.Connection.LocalPort != admin.HttpPort)
        {
            return false;
        }

        return AdminListenerGate.IsHomeNetwork(RequestOrigin.GetCaller(context), admin)
            || (admin.AllowRemote && await context.RequestServices.GetRequiredService<RemoteAdminSwitch>().IsOnAsync(context.RequestAborted).ConfigureAwait(false));
    }

    /// <summary>
    /// Serves one request from a published app folder: GET and HEAD only, a file with its pre-compressed variant, or
    /// <c>index.html</c> for a path without extension, with ETag, Last-Modified and 304.
    /// </summary>
    /// <param name="context">The request, with <c>PathBase</c> set to the app's prefix and <c>Path</c> relative to it.</param>
    /// <param name="files">The app folder, or <c>null</c> when it is not installed (404).</param>
    /// <param name="cacheControl">The <c>Cache-Control</c> value for a served file, from its path in the folder; <c>null</c> revalidates every file.</param>
    /// <returns>A task that completes when the response is written.</returns>
    internal static async Task ServeAsync(HttpContext context, IFileProvider? files, Func<string, string>? cacheControl = null)
    {
        var request = context.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "GET, HEAD";
            return;
        }

        // "/admin" without the slash: relative URLs in index.html must resolve below /admin/.
        if (!request.Path.HasValue)
        {
            context.Response.Redirect(request.PathBase + "/" + request.QueryString, permanent: false);
            return;
        }

        if (files is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var path = request.Path.Value!.TrimStart('/');
        if (path.Length == 0)
        {
            path = IndexFile;
        }

        // The provider refuses absolute paths, ".." and hidden files, so nothing outside the folder is reachable.
        var file = files.GetFileInfo(path);
        if (!file.Exists || file.IsDirectory)
        {
            if (Path.HasExtension(path))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            path = IndexFile;
            file = files.GetFileInfo(path);
            if (!file.Exists)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }

        if (!ContentTypes.TryGetContentType(path, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        var (body, encoding) = PickEncoding(request, files, path, file);
        var response = context.Response;
        var lastModified = TruncateToSeconds(body.LastModified);
        var etag = new EntityTagHeaderValue($"\"{body.Length:x}-{lastModified.ToUnixTimeSeconds():x}{encoding}\"");
        var headers = response.GetTypedHeaders();
        headers.ETag = etag;
        headers.LastModified = lastModified;
        response.Headers.CacheControl = cacheControl?.Invoke(path) ?? Revalidate;
        if (encoding is not null || HasCompressedVariant(files, path))
        {
            response.Headers.Vary = HeaderNames.AcceptEncoding;
        }

        if (IsNotModified(request, etag, lastModified))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.ContentType = contentType;
        response.ContentLength = body.Length;
        if (encoding is not null)
        {
            response.Headers.ContentEncoding = encoding;
        }

        if (HttpMethods.IsHead(request.Method))
        {
            return;
        }

        await response.SendFileAsync(body, context.RequestAborted).ConfigureAwait(false);
    }

    private static (IFileInfo Body, string? Encoding) PickEncoding(HttpRequest request, IFileProvider files, string path, IFileInfo plain)
    {
        var accepted = request.GetTypedHeaders().AcceptEncoding;
        foreach (var (encoding, suffix) in new[] { ("br", ".br"), ("gzip", ".gz") })
        {
            var wanted = accepted.Any(value =>
                value.Value.Equals(encoding, StringComparison.OrdinalIgnoreCase) && (value.Quality ?? 1) > 0);
            if (!wanted)
            {
                continue;
            }

            var compressed = files.GetFileInfo(path + suffix);
            if (compressed.Exists && !compressed.IsDirectory)
            {
                return (compressed, encoding);
            }
        }

        return (plain, null);
    }

    private static bool IsNotModified(HttpRequest request, EntityTagHeaderValue etag, DateTimeOffset lastModified)
    {
        var conditions = request.GetTypedHeaders();
        if (conditions.IfNoneMatch is { Count: > 0 } tags)
        {
            return tags.Any(tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(etag, useStrongComparison: false));
        }

        return conditions.IfModifiedSince is { } since && lastModified <= since;
    }

    private static DateTimeOffset TruncateToSeconds(DateTimeOffset value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, value.Second, value.Offset);

    private static bool HasCompressedVariant(IFileProvider files, string path) =>
        files.GetFileInfo(path + ".br").Exists || files.GetFileInfo(path + ".gz").Exists;

    private static FileExtensionContentTypeProvider CreateContentTypes()
    {
        var provider = new FileExtensionContentTypeProvider();
        provider.Mappings[".wasm"] = "application/wasm";
        provider.Mappings[".dat"] = "application/octet-stream";
        provider.Mappings[".webmanifest"] = "application/manifest+json";
        provider.Mappings[".blat"] = "application/octet-stream";
        provider.Mappings[".pdb"] = "application/octet-stream";
        return provider;
    }

    [LoggerMessage(EventId = 90, Level = LogLevel.Warning,
        Message = "The browser admin app is not installed: {Directory} does not exist, so /admin answers 404. Set Stratos:AdminAppDir to the published Server Manager.")]
    private static partial void LogNotInstalled(ILogger logger, string directory);
}
