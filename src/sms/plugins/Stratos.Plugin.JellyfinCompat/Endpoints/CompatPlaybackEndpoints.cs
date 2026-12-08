// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Stratos.Core.Items.Queries;
using Stratos.Core.Playback;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Plugin.JellyfinCompat.Playback;
using Stratos.Sdk;
using PlayMethod = Stratos.Sdk.Playback.PlayMethod;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Direct play for the Jellyfin apps (JFC-04a): <c>PlaybackInfo</c> with one media source per item that may be played as it
/// is, the file itself on <c>/Videos/{id}/stream</c> with ranges (served through STR-01), the playback reports (JFC-05), the encoding settings and the bitrate test the apps ask for before they play.
/// </summary>
/// <remarks>
/// <para>
/// The apps build the stream URL themselves (<c>/Videos/{id}/stream.{container}?Static=true&amp;mediaSourceId=…</c>) and put
/// their token in it as <c>ApiKey</c> or <c>api_key</c>, which <see cref="CompatCredentials"/> reads, or send the
/// <c>MediaBrowser</c> header. Neither ever appears in the log: the host holds ASP.NET's request lines at Warning, and these
/// routes log the item only.
/// </para>
/// <para>
/// With a <c>DeviceProfile</c> in the body, <c>PlaybackInfo</c> runs Stratos' playback decision (STR-02, JFC-04b): direct
/// play as before, or an HLS session (STR-03) whose <c>TranscodingUrl</c> the app opens (<see cref="CompatHlsEndpoints"/>).
/// Without one, every file is offered for direct play. A stream request is always answered with the original file,
/// whatever container or <c>Static</c> flag it names.
/// </para>
/// </remarks>
internal static partial class CompatPlaybackEndpoints
{
    /// <summary>The largest bitrate test Jellyfin answers, in bytes.</summary>
    internal const int MaxBitrateTestSize = 100_000_000;

    /// <summary>Jellyfin's <c>PlaybackErrorCode</c> for an item the app can play neither as it is nor converted.</summary>
    private const string NoCompatibleStream = "NoCompatibleStream";

    private const int DefaultBitrateTestSize = 102_400;
    private const int BitrateTestChunk = 64 * 1024;

    public static void Map(RouteGroupBuilder compat)
    {
        var playback = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        var stub = new CompatRouteMetadata(CompatRouteStatus.Stub);

        playback.MapMethods("/Items/{itemId:guid}/PlaybackInfo", [HttpMethods.Get, HttpMethods.Post], PlaybackInfoAsync);
        playback.MapMethods("/Videos/{itemId:guid}/stream", [HttpMethods.Get, HttpMethods.Head], StreamAsync);
        playback.MapMethods("/Videos/{itemId:guid}/stream.{container}", [HttpMethods.Get, HttpMethods.Head], StreamAsync);
        playback.MapGet("/Playback/BitrateTest", BitrateTest);

        // The playback reports (/Sessions/Playing*) are CompatProgressEndpoints (JFC-05).

        // Only the encoding settings, with Jellyfin's defaults: the other keys are server management, which is SSM's.
        playback.MapGet("/System/Configuration/{key}", (string key) =>
            string.Equals(key, "encoding", StringComparison.OrdinalIgnoreCase) ? Results.Json(new EncodingOptions(), CompatJson.Options) : Results.NotFound())
            .WithMetadata(stub);
    }

    private static async Task<IResult> PlaybackInfoAsync(
        Guid itemId,
        HttpRequest request,
        ClaimsPrincipal user,
        [FromServices] IItemBrowseQueries queries,
        [FromServices] IPlaybackSessions sessions,
        [FromServices] VideoBitrateRequest bitrates,
        [FromServices] ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        PlaybackInfoDto? body = null;
        if (HttpMethods.IsPost(request.Method) && request.ContentLength is not 0 && request.HasJsonContentType())
        {
            try
            {
                body = await JsonSerializer.DeserializeAsync<PlaybackInfoDto>(request.Body, CompatJson.Options, cancellationToken);
            }
            catch (JsonException)
            {
                return Results.BadRequest();
            }
        }

        var profile = Profile(user);
        if (await queries.GetAsync(itemId, profile, cancellationToken) is not { } item
            || (item.Kind != ItemKind.Movie && item.Kind != ItemKind.Episode && item.Kind != ItemKind.MoviePart))
        {
            return Results.NotFound();
        }

        long? partPositionMs = null;
        if (item.Kind == ItemKind.Movie
            && Guid.TryParse(body?.MediaSourceId ?? request.Query["MediaSourceId"].ToString(), out var sourceId)
            && await FindPartAsync(queries, itemId, sourceId, profile, cancellationToken) is { } requestedPart)
        {
            item = requestedPart;
        }
        else if (item.Kind == ItemKind.Movie && await MovieTimeline.LoadAsync(queries, item, profile, cancellationToken) is { } timeline)
        {
            var ticks = body?.StartTimeTicks ?? Long(request, "startTimeTicks") ?? 0;
            var (part, position) = timeline.Locate(Math.Max(0, ticks) / 10_000);
            partPositionMs = position;
            if (part.Id != itemId)
            {
                if (await queries.GetAsync(part.Id, profile, cancellationToken) is not { } selected)
                {
                    return Results.NotFound();
                }

                item = selected;
            }
        }

        if (item.Container is not { } container)
        {
            return Results.NotFound();
        }

        // ENG-04: only queued here; this answer does not wait for the measurement.
        await bitrates.RequestAsync(item.Id, item.Streams, cancellationToken);

        var source = BaseItemMapper.MapSource(item);
        var token = CompatCredentials.ReadToken(request);
        var playSessionId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

        // Without a DeviceProfile (GET, or an app that sends none or one without any play or transcode entry) the file is
        // offered as it is (JFC-04a): such a profile says nothing about what the app plays.
        if (body?.DeviceProfile is not { } device || ((device.DirectPlayProfiles ?? []).Count == 0 && (device.TranscodingProfiles ?? []).Count == 0))
        {
            return Results.Json(new PlaybackInfoResponse([DirectPlay(source, token)], playSessionId), CompatJson.Options);
        }

        var playback = CompatDeviceProfiles.ToRequest(body, Long(request, "maxStreamingBitrate"), Long(request, "startTimeTicks"), Int(request, "audioStreamIndex"), Int(request, "subtitleStreamIndex"));
        var decision = PlaybackDecider.Decide(new PlaybackSource(container, item.Streams, item.SizeBytes, item.PlaybackDurationMs), playback);
        var reasons = CompatDeviceProfiles.ToTranscodeReasons(decision.Reasons);
        var logger = loggers.CreateLogger(typeof(CompatPlaybackEndpoints).FullName!);
        var reasonText = string.Join(',', decision.Reasons);
        LogDecision(logger, itemId, playback.DeviceProfile.Name, decision.Method, reasonText);
        var appDevice = CompatCredentials.ReadDevice(request);
        var userAgent = request.Headers.UserAgent.ToString();
        var subtitleProfiles = string.Join(',', (device.SubtitleProfiles ?? []).Select(each => $"{each.Format}:{each.Method}"));
        if (CompatSubtitleProfileLogGate.ShouldLog(appDevice.DeviceId, subtitleProfiles))
        {
            LogSubtitleProfiles(logger, appDevice.Client, subtitleProfiles);
        }

        if (decision.Method == PlayMethod.DirectPlay)
        {
            var direct = DirectPlay(source, token) with { DefaultAudioStreamIndex = decision.AudioStreamIndex, DefaultSubtitleStreamIndex = decision.SubtitleStreamIndex };
            return Results.Json(new PlaybackInfoResponse([CompatSubtitleDelivery.Apply(direct, device, transcoded: false, token, appDevice, userAgent)], playSessionId), CompatJson.Options);
        }

        var refused = source with { SupportsDirectPlay = false, SupportsDirectStream = false, SupportsTranscoding = false, TranscodeReasons = reasons };
        if (body.EnableTranscoding == false || !Guid.TryParse(user.FindFirstValue(CompatClaims.SignIn), out var signInId))
        {
            return Results.Json(new PlaybackInfoResponse([CompatSubtitleDelivery.Apply(refused, device, transcoded: true, token, appDevice, userAgent)], playSessionId, NoCompatibleStream), CompatJson.Options);
        }

        var started = await sessions.StartAsync(new PlaybackSessionRequest(item.Id, profile, signInId, decision, partPositionMs ?? playback.StartPositionMs, item.PlaybackDurationMs), cancellationToken);
        if (started.IsFailure)
        {
            return Results.Json(new PlaybackInfoResponse([CompatSubtitleDelivery.Apply(refused, device, transcoded: true, token, appDevice, userAgent)], playSessionId, NoCompatibleStream), CompatJson.Options);
        }

        var session = started.Value.SessionId.ToString("N", CultureInfo.InvariantCulture);
        var url = $"/Videos/{source.Id}/master.m3u8?MediaSourceId={source.Id}&PlaySessionId={session}&TranscodeReasons={string.Join(',', reasons)}";
        if (token is not null)
        {
            url += $"&api_key={Uri.EscapeDataString(token)}";
        }

        var transcoded = refused with
        {
            SupportsTranscoding = true,
            TranscodingUrl = url,
            TranscodingSubProtocol = "hls",
            TranscodingContainer = "mp4",
            DefaultAudioStreamIndex = decision.AudioStreamIndex,
            DefaultSubtitleStreamIndex = decision.SubtitleStreamIndex,
        };
        return Results.Json(new PlaybackInfoResponse([CompatSubtitleDelivery.Apply(transcoded, device, transcoded: true, token, appDevice, userAgent)], session), CompatJson.Options);
    }

    private static MediaSourceInfo DirectPlay(MediaSourceInfo source, string? token)
    {
        var url = $"/Videos/{source.Id}/stream.{source.Container}?Static=true&mediaSourceId={source.Id}";
        if (token is not null)
        {
            url += $"&ApiKey={Uri.EscapeDataString(token)}";
        }

        return source with { DirectStreamUrl = url };
    }

    private static long? Long(HttpRequest request, string name) =>
        long.TryParse(request.Query[name].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static int? Int(HttpRequest request, string name) =>
        int.TryParse(request.Query[name].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    internal static async Task<BrowseItem?> FindPartAsync(
        IItemBrowseQueries queries, Guid filmId, Guid sourceId, Guid profileId, CancellationToken cancellationToken) =>
        sourceId != filmId && await queries.GetAsync(sourceId, profileId, cancellationToken) is { ParentId: { } parent } part
            && part.Kind == ItemKind.MoviePart && parent == filmId ? part : null;

    private static async Task<IResult> StreamAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user, [FromServices] IDirectPlayFiles files,
        [FromServices] IItemBrowseQueries queries, [FromServices] ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var sourceId = itemId;
        if (Guid.TryParse(request.Query["MediaSourceId"], out var requested)
            && await FindPartAsync(queries, itemId, requested, profile, cancellationToken) is { } part)
        {
            sourceId = part.Id;
        }

        var opened = await files.OpenAsync(sourceId, profile, cancellationToken);
        if (opened.IsFailure)
        {
            return StorageErrors.IsOffline(opened.Error) ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable) : Results.NotFound();
        }

        return new DirectPlayHttpResult(opened.Value, itemId, loggers.CreateLogger(typeof(CompatPlaybackEndpoints).FullName!));
    }

    /// <summary>Sends as many bytes as the app asks for, so it can measure the connection (jellyfin-web asks 0.5 to 3 MB).</summary>
    private static IResult BitrateTest(HttpRequest request)
    {
        var size = DefaultBitrateTestSize;
        if (request.Query.TryGetValue("size", out var values)
            && (!int.TryParse(values.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out size) || size is < 1 or > MaxBitrateTestSize))
        {
            return Results.BadRequest();
        }

        return Results.Stream(
            async body =>
            {
                // Random, so no compression on the way can make the line look faster; one block, repeated.
                var block = new byte[Math.Min(size, BitrateTestChunk)];
                Random.Shared.NextBytes(block);
                for (var left = size; left > 0; left -= block.Length)
                {
                    await body.WriteAsync(block.AsMemory(0, Math.Min(left, block.Length)), request.HttpContext.RequestAborted);
                }
            },
            "application/octet-stream");
    }

    [LoggerMessage(EventId = 70, Level = LogLevel.Information, Message = "Jellyfin playback of {ItemId} on {DeviceProfile}: {Method} ({Reasons}).")]
    private static partial void LogDecision(ILogger logger, Guid itemId, string deviceProfile, PlayMethod method, string reasons);

    // The app's name only: device names are often personal (LOGPRIV).
    [LoggerMessage(EventId = 71, Level = LogLevel.Debug, Message = "Jellyfin app {App} sent subtitle profiles: {Profiles}.")]
    private static partial void LogSubtitleProfiles(ILogger logger, string? app, string profiles);

    private static Guid Profile(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture);
}
