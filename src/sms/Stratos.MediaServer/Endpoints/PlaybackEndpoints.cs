// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Microsoft.Extensions.Options;
using Stratos.Core.Items.Queries;
using Stratos.Core.Playback;
using Stratos.Sdk;
using Stratos.Core.Server;
using Stratos.Core.Streaming;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Profiles;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Streaming;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps the playback decision (STR-02): <c>POST /api/v1/items/{id}/playback-info</c>, which answers how this device plays
/// the item and with which absolute URL, and the built-in device profiles a client starts from.
/// </summary>
internal static partial class PlaybackEndpoints
{
    /// <summary>The most entries a device profile's lists may have; a bound on the work one request causes.</summary>
    internal const int MaxProfileEntries = 64;

    /// <summary>The longest device profile name a request may carry; the name is logged.</summary>
    internal const int MaxProfileNameLength = 100;

    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapPlaybackEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/items/{id:guid}/playback-info", PlaybackInfoAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<PlaybackInfoResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithTags("Playback")
            .WithSummary("Ask how to play an item")
            .WithDescription(
                "Decides from the device profile whether the file plays as it is (directPlay), with the video copied into HLS (directStream), "
                + "or transcoded (transcode), with the reasons. Returns the absolute URL to open, with its stream token, and when the token "
                + "expires. Clients use the URL as it is and never build stream URLs themselves. "
                + "For a stacked film, startPositionMs is on the film timeline. partId and partPositionMs identify the selected file and its local start.");
        api.MapGet("/items/{id:guid}/quality-options", QualityOptionsAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<QualityOptionsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithTags("Playback")
            .WithSummary("List the quality steps for an item")
            .WithDescription(
                "The steps a viewer may choose while playing: auto, original (when the file's bitrate is known) and the transcode tiers "
                + "the file can reach, highest first. Send a step's maxBitrate as maxBitrate of playback-info to select it.");
        api.MapGet("/device-profiles", () => Results.Ok(BuiltInDeviceProfiles.All))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<IReadOnlyList<DeviceProfileDto>>(StatusCodes.Status200OK)
            .WithTags("Playback")
            .WithSummary("List the built-in device profiles")
            .WithDescription("The profiles the server ships (samsung-tizen, android-tv-media3, desktop-mpv). From research until the device spikes confirm them.");
        api.MapGet("/device-profiles/{name}", (string name) =>
                BuiltInDeviceProfiles.Find(name) is { } profile ? Results.Ok(profile) : ProblemResult.From(PlaybackErrors.DeviceProfileNotFound(name)))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<DeviceProfileDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Playback")
            .WithSummary("Get a built-in device profile");
        return api;
    }

    private static async Task<IResult> QualityOptionsAsync(
        Guid id,
        ClaimsPrincipal user,
        IItemBrowseQueries items,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.Forbidden);
        }

        // Through the visibility filter (D-13): an item the profile may not see is a 404 like a missing one.
        if (await items.GetAsync(id, profileId, cancellationToken) is not { } item)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        if (item.Container is not { Length: > 0 } container)
        {
            return ProblemResult.From(PlaybackErrors.NotPlayable);
        }

        return Results.Ok(PlaybackQualityOptions.For(new PlaybackSource(container, item.Streams, item.SizeBytes, item.PlaybackDurationMs)));
    }

    private static async Task<IResult> PlaybackInfoAsync(
        Guid id,
        PlaybackInfoRequest request,
        ClaimsPrincipal user,
        HttpContext context,
        IItemBrowseQueries items,
        IStreamTokens tokens,
        IPlaybackSessions sessions,
        HlsSessionManager hls,
        IOptions<HlsOptions> hlsOptions,
        IServerDescription server,
        IFfmpegProvider ffmpeg,
        VideoBitrateRequest bitrates,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            || !Guid.TryParse(user.FindFirstValue(StratosClaims.Session), out var signInId))
        {
            return ProblemResult.From(AuthErrors.Forbidden);
        }

        if (Validate(request) is { } invalid)
        {
            return ProblemResult.Validation(invalid);
        }

        // Through the visibility filter (D-13): an item the profile may not see is a 404 like a missing one.
        if (await items.GetAsync(id, profileId, cancellationToken) is not { } item)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var timeline = item.Kind == ItemKind.Movie ? await MovieTimeline.LoadAsync(items, item, profileId, cancellationToken) : null;
        Guid? partId = null;
        long? partPositionMs = null;
        if (timeline is not null)
        {
            var (part, position) = timeline.Locate(request.StartPositionMs ?? 0);
            partId = part.Id;
            partPositionMs = position;
            if (part.Id != id)
            {
                if (await items.GetAsync(part.Id, profileId, cancellationToken) is not { } selected)
                {
                    return ProblemResult.From(MediaItemErrors.NotFound(id));
                }

                item = selected;
            }
        }

        if (item.Container is not { Length: > 0 } container)
        {
            return ProblemResult.From(PlaybackErrors.NotPlayable);
        }

        var sourceId = item.Id;
        var ffmpegResult = await ffmpeg.GetAsync(cancellationToken);
        var canEncodeHevc = ffmpegResult.Toolchain?.Capabilities.CanEncode("libx265") == true;
        var decision = PlaybackDecider.Decide(new PlaybackSource(container, item.Streams, item.SizeBytes, item.PlaybackDurationMs), request, canEncodeHevc);
        var logger = loggers.CreateLogger(typeof(PlaybackEndpoints));
        var reasons = string.Join(',', decision.Reasons);
        var profileName = ForLog(request.DeviceProfile.Name);
        LogDecision(logger, id, profileName, decision.Method, reasons);

        var token = await tokens.IssueAsync(sourceId, profileId, signInId, item.PlaybackDurationMs, cancellationToken);
        if (token.IsFailure)
        {
            return ProblemResult.From(token.Error);
        }

        // ENG-04: only queued here, before a session starts, so a failure here leaves no session behind;
        // this answer does not wait for the measurement.
        await bitrates.RequestAsync(sourceId, item.Streams, cancellationToken);

        string path;
        string contentType;
        Guid? sessionId = null;
        if (decision.Method == PlayMethod.DirectPlay)
        {
            path = $"{ApiEndpoints.V1Prefix}/items/{sourceId}/stream";
            contentType = MediaContentTypes.For("file." + container);
        }
        else
        {
            var started = await sessions.StartAsync(new PlaybackSessionRequest(sourceId, profileId, signInId, decision, partPositionMs ?? request.StartPositionMs, item.PlaybackDurationMs), cancellationToken);
            if (started.IsFailure)
            {
                return ProblemResult.From(started.Error);
            }

            (sessionId, path, contentType) = (started.Value.SessionId, started.Value.Path, started.Value.ContentType);
        }

        var top = item.Streams.Where(each => each.Kind == MediaStreamKind.Video)
            .MaxBy(each => (long)(each.Width ?? 0) * (each.Height ?? 0));

        // Absolute, with the scheme and host the client used (the real ones behind a trusted proxy, NET1-01).
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var url = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}{path}{separator}{StreamEndpoints.TokenParameter}={Uri.EscapeDataString(token.Value.Token)}";
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new PlaybackInfoResponse
        {
            ItemId = id,
            PartId = partId,
            PartPositionMs = partPositionMs,
            Method = decision.Method,
            StreamUrl = url,
            ExpiresAt = token.Value.ExpiresAt,
            ContentType = contentType,
            Reasons = decision.Reasons,
            Streams = item.Streams,
            DurationMs = item.PlaybackDurationMs,
            AudioStreamIndex = decision.AudioStreamIndex,
            SubtitleStreamIndex = decision.SubtitleStreamIndex,
            SessionId = sessionId,
            ServerId = server.Id,
            Load = new ServerLoadDto(hls.Count, Math.Max(0, hlsOptions.Value.MaxSessions - hls.Count)),
            Bitrate = item.SizeBytes is > 0 and var size && item.PlaybackDurationMs is > 0 and var duration ? size * 8000 / duration : null,
            VideoWidth = top?.Width,
            VideoHeight = top?.Height,
            Hdr = top?.Hdr is { } hdr && hdr != HdrFormat.Sdr ? hdr : null,
            Quality = decision.Quality,
            TargetBitrateBps = decision.TargetBitrateBps,
        });
    }

    private static Dictionary<string, string[]>? Validate(PlaybackInfoRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var profile = request.DeviceProfile;
        if (profile is null)
        {
            errors["deviceProfile"] = ["The device profile is required."];
            return errors;
        }

        if (profile.Name is { Length: > MaxProfileNameLength })
        {
            errors["deviceProfile.name"] = [$"At most {MaxProfileNameLength} characters."];
        }

        var lists = new (string Name, int Count)[]
        {
            ("directPlay", profile.DirectPlay?.Count ?? 0),
            ("transcodeVideoCodecs", profile.TranscodeVideoCodecs?.Count ?? 0),
            ("transcodeAudioCodecs", profile.TranscodeAudioCodecs?.Count ?? 0),
            ("codecLimits", profile.CodecLimits.Count),
            ("subtitleFormats", profile.SubtitleFormats.Count),
        };
        foreach (var (name, count) in lists)
        {
            if (count > MaxProfileEntries)
            {
                errors[$"deviceProfile.{name}"] = [$"At most {MaxProfileEntries} entries."];
            }
        }

        if (profile.DirectPlay?.Any(each => each is null || each.Containers.Count > MaxProfileEntries || each.VideoCodecs.Count > MaxProfileEntries || each.AudioCodecs.Count > MaxProfileEntries) == true)
        {
            errors["deviceProfile.directPlay"] = [$"Each entry has at most {MaxProfileEntries} containers and codecs of each kind."];
        }

        if (request.DeviceCapabilities is { } capabilities)
        {
            var reported = new (string Name, int Count)[]
            {
                ("videoCodecs", capabilities.VideoCodecs.Count),
                ("audioCodecs", capabilities.AudioCodecs.Count),
                ("hdrFormats", capabilities.HdrFormats?.Count ?? 0),
            };
            foreach (var (name, count) in reported)
            {
                if (count > MaxProfileEntries)
                {
                    errors[$"deviceCapabilities.{name}"] = [$"At most {MaxProfileEntries} entries."];
                }
            }

            if (capabilities.VideoCodecs.Any(each => each?.Codec is null || each.Profiles?.Count > MaxProfileEntries)
                || capabilities.AudioCodecs.Any(each => each?.Codec is null))
            {
                errors["deviceCapabilities"] = [$"Each entry names its codec and has at most {MaxProfileEntries} profiles."];
            }
        }

        if (request.MaxBitrate is <= 0 || profile.MaxBitrate is <= 0)
        {
            errors["maxBitrate"] = ["A bitrate cap is a positive number of bits per second."];
        }

        if (request.StartPositionMs is < 0)
        {
            errors["startPositionMs"] = ["The start position is zero or more."];
        }

        return errors.Count > 0 ? errors : null;
    }

    /// <summary>
    /// The client's device profile name for a log line: without control characters, line or paragraph separators and format characters (bidirectional overrides), so
    /// that it cannot start a forged line (SEC-R4, L1). Its length is checked by <see cref="Validate"/>.
    /// </summary>
    private static string ForLog(string? name) => string.Concat((name ?? string.Empty)
        .Where(character => !char.IsControl(character) && char.GetUnicodeCategory(character) is not (UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Format)));

    [LoggerMessage(EventId = 50, Level = LogLevel.Information, Message = "Playback of {ItemId} on {DeviceProfile}: {Method} ({Reasons}).")]
    private static partial void LogDecision(ILogger logger, Guid itemId, string deviceProfile, PlayMethod method, string reasons);
}
