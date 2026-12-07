// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Decisions;

/// <summary>
/// Decides how a device plays an item (STR-02): direct play when the device takes the file as it is, otherwise direct
/// stream (the video copied into HLS, the audio copied or re-encoded), otherwise a transcode. Every reason direct play
/// was not chosen is returned, not only the first.
/// </summary>
/// <remarks>
/// <para>
/// Original code. The order of the checks and the reason codes follow the ideas of Jellyfin's <c>StreamBuilder</c>
/// (read, not copied): a direct-play profile must match the container, the video codec and the audio codec together;
/// codec limits, HDR, audio channels, bitrate and subtitles can each rule direct play out.
/// </para>
/// <para>
/// The HLS output (STR-03) is fragmented MP4, so a stream can be copied only when the device accepts its codec from
/// the server (<see cref="DeviceProfileDto.TranscodeVideoCodecs"/>, <see cref="DeviceProfileDto.TranscodeAudioCodecs"/>).
/// The server encodes video in software as H.264 only (STR-03.4; hardware and HEVC encoding come with TRN), so a
/// transcode targets H.264 whenever the device lists it.
/// </para>
/// <para>
/// A file that was not probed yet (no streams) is played directly when its container matches a profile; otherwise it
/// is transcoded with both actions set and no stream index, which means "the file's first stream of that kind".
/// </para>
/// </remarks>
public static class PlaybackDecider
{
    /// <summary>The video codecs the server can encode (STR-03.4).</summary>
    public static readonly IReadOnlyList<string> EncodableVideoCodecs = ["h264"];

    /// <summary>The audio codecs the server can encode.</summary>
    public static readonly IReadOnlyList<string> EncodableAudioCodecs = ["aac", "ac3", "eac3", "mp3", "opus", "flac"];

    private static readonly StringComparer _names = StringComparer.OrdinalIgnoreCase;

    /// <summary>The transcode tiers, from the lowest up; <see cref="PlaybackQualityOptions"/> offers the same steps.</summary>
    internal static readonly (string Name, int Width, int Height, long Bitrate)[] Ladder =
    [
        (PlaybackQualities.P360, 640, 360, 750_000),
        (PlaybackQualities.P480, 854, 480, 1_500_000),
        (PlaybackQualities.P720, 1280, 720, 4_000_000),
        (PlaybackQualities.P1080, 1920, 1080, 8_000_000),
        (PlaybackQualities.P1080High, 1920, 1080, 20_000_000),
        (PlaybackQualities.P2160, 3840, 2160, 25_000_000),
        (PlaybackQualities.P2160High, 3840, 2160, 40_000_000),
    ];

    /// <summary>Decides how to play a source on a device.</summary>
    /// <param name="source">The item's file.</param>
    /// <param name="request">The device profile and the choices of this playback.</param>
    /// <param name="serverCanEncodeHevc">Whether the cached FFmpeg capabilities include the software HEVC encoder.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static PlaybackDecision Decide(PlaybackSource source, PlaybackInfoRequest request, bool serverCanEncodeHevc = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.DeviceProfile);

        // What the device reports it decodes narrows the profile (GAPS #71); without a report the profile stands alone.
        var capabilities = request.DeviceCapabilities;
        var profile = DeviceCapabilityLimits.Apply(request.DeviceProfile, capabilities);
        var container = ContainerNames.Normalize(source.Container);
        var probed = source.Streams.Count > 0;
        var video = PrimaryVideo(source.Streams);
        var audio = ChooseAudio(source.Streams, request.AudioStreamIndex);
        var subtitle = request.SubtitleStreamIndex is { } wanted
            ? source.Streams.FirstOrDefault(stream => stream.Index == wanted && stream.Kind == MediaStreamKind.Subtitle)
            : null;
        var cap = Min(profile.MaxBitrate, request.MaxBitrate);

        var videoProblems = VideoProblems(video, profile);
        var audioChannelsOk = audio?.Channels is not { } channels
            || Min(profile.MaxAudioChannels, DeviceCapabilityLimits.MaxChannels(capabilities, audio.Codec)) is not { } maxChannels
            || channels <= maxChannels;
        var bitrateOk = cap is null || source.Bitrate is not { } bitrate || bitrate <= cap;
        // A device that takes text subtitles as a file (JFC-04.3) needs no burn-in for them; pictures it must draw itself (Embed) or have burned in.
        var subtitleOk = subtitle is null
            || profile.SubtitleFormats.Contains(subtitle.Codec, _names)
            || (profile.ExternalSubtitleFormats.Count > 0 && !SubtitleCodecs.IsImage(subtitle.Codec));

        var reasons = new List<string>();
        var containerProfiles = profile.DirectPlay.Where(each => each.Containers.Contains(container, _names)).ToArray();
        if (containerProfiles.Length == 0)
        {
            reasons.Add(PlaybackReasons.ContainerNotSupported);
        }
        else if (probed)
        {
            var videoProfiles = video is null ? containerProfiles : [.. containerProfiles.Where(each => each.VideoCodecs.Contains(video.Codec, _names))];
            if (videoProfiles.Length == 0)
            {
                reasons.Add(PlaybackReasons.VideoCodecNotSupported);
            }
            else if (audio is not null && !videoProfiles.Any(each => each.AudioCodecs.Contains(audio.Codec, _names)))
            {
                reasons.Add(PlaybackReasons.AudioCodecNotSupported);
            }
        }

        reasons.AddRange(videoProblems);
        Add(reasons, !audioChannelsOk, PlaybackReasons.AudioChannelsNotSupported);
        Add(reasons, !bitrateOk, PlaybackReasons.BitrateTooHigh);
        Add(reasons, !subtitleOk, PlaybackReasons.SubtitleFormatNotSupported);
        reasons = [.. reasons.Distinct(StringComparer.Ordinal)];

        if (reasons.Count == 0)
        {
            return new PlaybackDecision(
                PlayMethod.DirectPlay, [], video?.Index, audio?.Index, subtitle?.Index, StreamAction.None, StreamAction.None,
                video?.Codec, audio?.Codec, false, null, null, cap, Min(profile.MaxAudioChannels, DeviceCapabilityLimits.MaxChannels(capabilities, audio?.Codec)));
        }

        // Not probed: nothing is known to copy, so both are re-encoded from the file's first streams.
        var hasVideo = video is not null || !probed;
        var hasAudio = audio is not null || !probed;
        var burnIn = subtitle is not null && !subtitleOk && hasVideo;
        var copyVideo = video is not null
            && profile.TranscodeVideoCodecs.Contains(video.Codec, _names)
            && videoProblems.Count == 0
            && bitrateOk
            && !burnIn;
        var copyAudio = audio is not null
            && profile.TranscodeAudioCodecs.Contains(audio.Codec, _names)
            && audioChannelsOk

            // GAPS #95: a session whose video is re-encoded re-encodes its audio too, in every run. A copied track cannot be
            // trimmed to a resume point (it starts at the source keyframe, over a second early), and one audio codec keeps
            // init.mp4 the same across seeks.
            && (hasVideo ? copyVideo : bitrateOk);

        var videoCodec = !hasVideo ? null : copyVideo ? video!.Codec : Target(profile.TranscodeVideoCodecs, EncodableVideoCodecs);
        var audioCodec = !hasAudio ? null : copyAudio ? audio!.Codec : Target(profile.TranscodeAudioCodecs, EncodableAudioCodecs);
        var limit = videoCodec is null ? null : profile.CodecLimits.FirstOrDefault(each => _names.Equals(each.Codec, videoCodec));
        var method = hasVideo ? (copyVideo ? PlayMethod.DirectStream : PlayMethod.Transcode) : (copyAudio ? PlayMethod.DirectStream : PlayMethod.Transcode);
        var decision = new PlaybackDecision(
            method,
            reasons,
            video?.Index,
            audio?.Index,
            subtitle?.Index,
            !hasVideo ? StreamAction.None : copyVideo ? StreamAction.Copy : StreamAction.Transcode,
            !hasAudio ? StreamAction.None : copyAudio ? StreamAction.Copy : StreamAction.Transcode,
            videoCodec,
            audioCodec,
            burnIn,
            copyVideo ? null : Min(profile.MaxWidth, limit?.MaxWidth),
            copyVideo ? null : Min(profile.MaxHeight, limit?.MaxHeight),
            cap,
            Min(profile.MaxAudioChannels, DeviceCapabilityLimits.MaxChannels(capabilities, audioCodec)))
        {
            ToneMapHdr = NeedsToneMapping(video, profile.HdrFormats, videoCodec, copyVideo ? video?.BitDepth ?? 8 : 8),
        };

        if (decision.Video != StreamAction.Transcode || video is null)
        {
            return decision;
        }

        var clientCanEncodeHevc = profile.TranscodeVideoCodecs.Contains("hevc", _names);
        var sourceWidth = video.Width ?? int.MaxValue;
        var sourceHeight = video.Height ?? int.MaxValue;
        var tier = Ladder
            .Where(each => each.Height <= sourceHeight && each.Width <= sourceWidth)
            .Where(each => profile.MaxHeight is null || each.Height <= profile.MaxHeight)
            .Where(each => profile.MaxWidth is null || each.Width <= profile.MaxWidth)
            .Where(each => each.Height < 2160 || (clientCanEncodeHevc && serverCanEncodeHevc))
            .Where(each => cap is null || each.Bitrate <= cap)
            .LastOrDefault();
        if (tier.Name is null)
        {
            tier = Ladder[0];
        }

        // The source's bitrate never picks the tier (a thin 1080p file stays 1080p); it only lowers the target, which also
        // never exceeds the cap.
        var target = Min(Min(tier.Bitrate, cap), video.Bitrate ?? source.Bitrate) ?? tier.Bitrate;
        var tierIs4k = tier.Height == 2160;
        var tierCodecLimit = tierIs4k
            ? profile.CodecLimits.FirstOrDefault(each => _names.Equals(each.Codec, "hevc"))
            : null;
        var maxWidth = tierIs4k ? Min(Min(profile.MaxWidth, tierCodecLimit?.MaxWidth), Min(video.Width, tier.Width)) : Min(decision.MaxWidth, tier.Width);
        var maxHeight = tierIs4k ? Min(Min(profile.MaxHeight, tierCodecLimit?.MaxHeight), Min(video.Height, tier.Height)) : Min(decision.MaxHeight, tier.Height);
        return decision with
        {
            Quality = tier.Name,
            TargetBitrateBps = target,
            MaxBitrate = cap,
            MaxWidth = maxWidth,
            MaxHeight = maxHeight,
            VideoCodec = tierIs4k ? "hevc" : decision.VideoCodec,
            ToneMapHdr = NeedsToneMapping(video, profile.HdrFormats, tierIs4k ? "hevc" : decision.VideoCodec, 8),
        };
    }

    internal static bool NeedsToneMapping(
        MediaStreamDto? sourceVideo,
        IReadOnlyCollection<HdrFormat> deviceHdrFormats,
        string? outputVideoCodec,
        int outputBitDepth)
    {
        if (sourceVideo?.Hdr is not { } hdr || hdr == HdrFormat.Sdr)
        {
            return false;
        }

        var outputCarriesHdr = outputBitDepth >= 10
            && (string.Equals(outputVideoCodec, "hevc", StringComparison.OrdinalIgnoreCase)
                || string.Equals(outputVideoCodec, "av1", StringComparison.OrdinalIgnoreCase));
        return !outputCarriesHdr || !deviceHdrFormats.Contains(hdr);
    }

    /// <summary>The video stream the decision is about: the first one inside the file.</summary>
    internal static MediaStreamDto? PrimaryVideo(IReadOnlyList<MediaStreamDto> streams) =>
        streams.FirstOrDefault(stream => stream.Kind == MediaStreamKind.Video && !stream.IsExternal);

    private static MediaStreamDto? ChooseAudio(IReadOnlyList<MediaStreamDto> streams, int? wanted)
    {
        var audio = streams.Where(stream => stream.Kind == MediaStreamKind.Audio && !stream.IsExternal).ToArray();
        return (wanted is { } index ? audio.FirstOrDefault(stream => stream.Index == index) : null)
            ?? audio.FirstOrDefault(stream => stream.IsDefault)
            ?? audio.FirstOrDefault();
    }

    private static List<string> VideoProblems(MediaStreamDto? video, DeviceProfileDto profile)
    {
        var problems = new List<string>();
        if (video is null)
        {
            return problems;
        }

        var limit = profile.CodecLimits.FirstOrDefault(each => _names.Equals(each.Codec, video.Codec));
        Add(problems, limit?.Profiles is { } profiles && video.Profile is { } name && !profiles.Contains(name, _names), PlaybackReasons.VideoProfileNotSupported);
        Add(problems, limit?.MaxLevel is { } maxLevel && video.Level > maxLevel, PlaybackReasons.VideoLevelNotSupported);
        Add(problems, Above(video.Width, Min(profile.MaxWidth, limit?.MaxWidth)) || Above(video.Height, Min(profile.MaxHeight, limit?.MaxHeight)), PlaybackReasons.VideoResolutionNotSupported);
        Add(problems, limit?.MaxBitDepth is { } maxDepth && video.BitDepth > maxDepth, PlaybackReasons.VideoBitDepthNotSupported);

        // A small margin: 23.976 is reported as 23.98, 59.94 as 59.9401.
        Add(problems, limit?.MaxFrameRate is { } maxRate && video.FrameRate > maxRate + 0.01, PlaybackReasons.VideoFrameRateNotSupported);
        Add(problems, limit?.MaxBitrate is { } maxBitrate && video.Bitrate > maxBitrate, PlaybackReasons.BitrateTooHigh);
        Add(problems, video.Hdr is { } hdr && hdr != HdrFormat.Sdr && !profile.HdrFormats.Contains(hdr), PlaybackReasons.HdrFormatNotSupported);
        return problems;
    }

    private static string Target(IReadOnlyList<string> accepted, IReadOnlyList<string> encodable) =>
        accepted.FirstOrDefault(codec => encodable.Contains(codec, _names))?.ToLowerInvariant() ?? encodable[0];

    private static bool Above(int? value, int? max) => value is { } actual && max is { } limit && actual > limit;

    private static void Add(List<string> reasons, bool condition, string reason)
    {
        if (condition)
        {
            reasons.Add(reason);
        }
    }

    private static int? Min(int? a, int? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static long? Min(long? a, long? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);
}
