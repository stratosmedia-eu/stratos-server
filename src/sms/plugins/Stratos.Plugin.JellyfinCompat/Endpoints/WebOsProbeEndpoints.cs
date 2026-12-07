// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Stratos.Core.Net;
using Stratos.Plugin.JellyfinCompat.WebOsProbe;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The webOS probe (TVW-S0): a test page that the Jellyfin for webOS wrapper loads from the compat port, and the
/// report it sends back to the log. Mapped only when <see cref="JellyfinCompatOptions.WebOsProbe"/> is on.
/// </summary>
/// <remarks>
/// The wrapper reads <c>/web/manifest.json</c>, then opens the page named by its <c>start_url</c>. The page is
/// anonymous by design: the report holds only what the page shows on screen, and nothing is stored.
/// </remarks>
internal static partial class WebOsProbeEndpoints
{
    /// <summary>The logger category of the probe reports and of the start-up warning.</summary>
    public const string LogCategory = "Stratos.Plugin.JellyfinCompat.WebOsProbe";

    /// <summary>The rate-limit policy of the report route.</summary>
    public const string RateLimitPolicy = "webos-probe-report";

    /// <summary>The largest report body accepted, in bytes; a larger one is answered with 413.</summary>
    public const int MaxReportBytes = 8 * 1024;

    /// <summary>The number of reports one remote address may send per minute.</summary>
    public const int ReportsPerMinute = 5;

    private const string ManifestJson = "{\"name\":\"Stratos probe\",\"start_url\":\"probe.html\"}";
    private const string JsonMediaType = "application/json";
    private const string PageMediaType = "text/html; charset=utf-8";

    /// <summary>Maps the probe routes below the compat group and warns that the probe is on.</summary>
    /// <param name="compat">The compat group, which answers on the compat port only.</param>
    /// <param name="loggers">The factory of the loggers of the host.</param>
    public static void Map(IEndpointRouteBuilder compat, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(loggers);

        LogProbeOn(loggers.CreateLogger(LogCategory));

        var page = WebOsProbePage.Read();
        compat.MapGet("/web/manifest.json", () => Results.Content(ManifestJson, JsonMediaType)).AllowAnonymous();
        compat.MapGet("/web/probe.html", () => Results.Content(page, PageMediaType)).AllowAnonymous();
        compat.MapPost("/web/probe-report", SubmitReportAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicy);
    }

    /// <summary>
    /// Configures the rate limit of the report route: a fixed window per client address as the host classified it (the real
    /// client behind a trusted proxy, <see cref="CallerOrigin"/>), without an exemption for loopback.
    /// </summary>
    /// <param name="options">The rate-limiter options of the host.</param>
    public static void ConfigureRateLimit(RateLimiterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy<string>(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Features.Get<CallerOrigin>()?.Address ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = ReportsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
    }

    /// <summary>Accepts one report from the probe page, logs its values, and answers 204.</summary>
    /// <param name="request">The report request.</param>
    /// <param name="loggers">The factory of the loggers of the host.</param>
    /// <param name="cancellationToken">Token to cancel reading the body.</param>
    /// <returns>204 when logged; 400 when the body is not a JSON object; 413 when it is too large; 415 when it is not JSON.</returns>
    private static async Task<IResult> SubmitReportAsync(HttpRequest request, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var mediaType = request.ContentType?.Split(';')[0].Trim();
        if (!string.Equals(mediaType, JsonMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        if (request.ContentLength is > MaxReportBytes)
        {
            return Results.StatusCode(StatusCodes.Status413RequestEntityTooLarge);
        }

        var body = await ReadBoundedAsync(request.Body, MaxReportBytes, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Results.StatusCode(StatusCodes.Status413RequestEntityTooLarge);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest();
            }

            // Described first: a report is at most 8 KB, and the log's own level check cannot skip the work anyway.
            var facts = WebOsProbeFacts.Describe(document.RootElement);
            var logger = loggers.CreateLogger(LogCategory);
            LogReport(logger, facts);

            return Results.NoContent();
        }
    }

    /// <summary>Reads at most <paramref name="limit"/> bytes; a longer body gives <c>null</c>, so an unlimited chunked body cannot fill the memory.</summary>
    private static async Task<byte[]?> ReadBoundedAsync(Stream body, int limit, CancellationToken cancellationToken)
    {
        var buffer = new byte[limit + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await body.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total > limit ? null : buffer.AsSpan(0, total).ToArray();
    }

    [LoggerMessage(
        EventId = 4200,
        EventName = "WebOsProbeReport",
        Level = LogLevel.Information,
        Message = "webOS probe report: {Facts}")]
    private static partial void LogReport(ILogger logger, string facts);

    [LoggerMessage(
        EventId = 4201,
        EventName = "WebOsProbeOn",
        Level = LogLevel.Warning,
        Message = "Plugins:jellyfin_compat:WebOsProbe is on: the webOS probe page is served on the compat port and accepts its reports. Use this on a test server only.")]
    private static partial void LogProbeOn(ILogger logger);
}
