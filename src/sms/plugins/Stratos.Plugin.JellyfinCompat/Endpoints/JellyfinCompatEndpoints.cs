// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>Maps the Jellyfin-compatible routes. They live at the root, as Jellyfin's do, and answer on the compat port only.</summary>
/// <remarks>
/// Every route here carries <see cref="CompatRouteMetadata"/>, which <see cref="CompatPortPolicy"/> reads, answers in Jellyfin's JSON conventions
/// (<see cref="CompatJson"/>), and is left out of the OpenAPI document of the native API. The route shapes are
/// Jellyfin's; the code is ours (DECISIONS.md D-04).
/// </remarks>
public static partial class JellyfinCompatEndpoints
{
    /// <summary>Maps every compat route and the catch-all that records what clients ask for beyond them.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapJellyfinCompat(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var compat = app.MapGroup(string.Empty)
            .WithMetadata(new CompatRouteMetadata(CompatRouteStatus.Done))
            .ExcludeFromDescription()
            .AddEndpointFilter(static (context, next) =>
            {
                // Jellyfin's error answers have no Problem Details body (GAPS #37); the host's pages stay off on this port.
                CompatAuthenticationHandler.SkipStatusCodePages(context.HttpContext);
                return next(context);
            });

        // Public by design: a client has to identify the server before it can sign in.
        compat.MapGet("/System/Info/Public", GetPublicSystemInfo).AllowAnonymous();
        compat.MapMethods("/System/Ping", [HttpMethods.Get, HttpMethods.Post], Ping).AllowAnonymous();
        compat.MapGet("/Branding/Configuration", GetBranding).AllowAnonymous();

        // The login page asks both before anyone has signed in; Stratos has no Quick Connect.
        compat.MapGet("/QuickConnect/Enabled", () => Results.Json(false, CompatJson.Options)).AllowAnonymous();

        // Sign-in, users and sessions (JFC-02).
        CompatUserEndpoints.Map(compat);

        // Browsing (JFC-03a): views, item lists, item details, seasons, episodes, latest.
        CompatBrowseEndpoints.Map(compat);
        CompatCollectionEndpoints.Map(compat);

        // Images (JFC-03.3): /Items/{id}/Images/{type}[/{index}], mapped onto the image service.
        CompatImageEndpoints.Map(compat);

        // The start-up routes (JFC-03b): display preferences, resume, next up, genres, the avatar.
        CompatStartupEndpoints.Map(compat);

        // The small routes the apps ask for beyond browsing (JFC-03c).
        CompatExtrasEndpoints.Map(compat);

        // Direct play (JFC-04a): PlaybackInfo, the stream with ranges, the playback reports, the bitrate test.
        CompatPlaybackEndpoints.Map(compat);
        CompatHlsEndpoints.Map(compat);

        // The subtitle files the apps fetch from a stream's DeliveryUrl (JFC-04.3).
        CompatSubtitleEndpoints.Map(compat);

        // The scrub previews (TRK-03).
        CompatTrickplayEndpoints.Map(compat);
        CompatProgressEndpoints.Map(compat);

        // The webOS probe (TVW-S0): a test tool, mapped only when its switch is on.
        var options = app.ServiceProvider.GetRequiredService<IOptions<JellyfinCompatOptions>>().Value;
        if (options.WebOsProbe)
        {
            WebOsProbeEndpoints.Map(compat, app.ServiceProvider.GetRequiredService<ILoggerFactory>());
        }

        compat.MapFallback("{*path}", UnknownRoute)
            .WithMetadata(new CompatRouteMetadata(CompatRouteStatus.Fallback));
        return app;
    }

    private static IResult GetPublicSystemInfo(HttpRequest request, IServerDescription server, IOptions<JellyfinCompatOptions> options) =>
        Results.Json(
            new PublicSystemInfo(
                LocalAddress: options.Value.PublishedUrl?.TrimEnd('/') ?? $"{request.Scheme}://{request.Host}",
                ServerName: server.Name,
                Version: JellyfinTarget.Version,
                ProductName: options.Value.ProductName,
                Id: server.Id,

                // Stratos has its own first-run setup (SSM); a Jellyfin client must never start Jellyfin's wizard.
                StartupWizardCompleted: true),
            CompatJson.Options);

    private static IResult Ping(IOptions<JellyfinCompatOptions> options) =>
        Results.Json(options.Value.ProductName, CompatJson.Options);

    private static IResult GetBranding() =>
        Results.Json(new BrandingOptionsDto(LoginDisclaimer: null, CustomCss: null, SplashscreenEnabled: false), CompatJson.Options);

    /// <summary>Answers 404 and records who asked for what, which decides the next routes to build (JFC-01.4).</summary>
    private static IResult UnknownRoute(HttpContext context, ILoggerFactory loggers)
    {
        var logger = loggers.CreateLogger(typeof(JellyfinCompatEndpoints).FullName!);
        if (logger.IsEnabled(LogLevel.Information))
        {
            var request = context.Request;
            var client = CompatClient.From(request.Headers);

            // Parameter names only: a Jellyfin client may send its token as the value of api_key.
            var parameters = CompatClient.ParameterNames(request.QueryString.Value ?? string.Empty);
            var method = CompatClient.Clean(request.Method, 10);
            // Tokens can also sit in the path (a credential segment, or a key in an unknown route): those are redacted.
            var path = CompatClient.PathForLog(request.Path.Value ?? string.Empty);
            LogUnknownRoute(logger, method, path, parameters, client.Name, client.Version);
        }

        return Results.NotFound();
    }

    [LoggerMessage(
        EventId = 4100,
        EventName = "UnknownCompatRoute",
        Level = LogLevel.Information,
        Message = "Unknown compat route {Method} {Path} (query parameters: {Parameters}) asked by {Client} {ClientVersion}")]
    private static partial void LogUnknownRoute(ILogger logger, string method, string path, string parameters, string client, string clientVersion);
}
