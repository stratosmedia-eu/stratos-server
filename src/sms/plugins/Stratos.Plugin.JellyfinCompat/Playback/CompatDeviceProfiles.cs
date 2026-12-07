// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Streaming.Decisions;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.JellyfinCompat.Playback;

/// <summary>
/// Turns a Jellyfin app's <c>DeviceProfile</c> into Stratos' device profile, so the one playback decision (STR-02)
/// serves the Jellyfin apps too (JFC-04b), and the decision's reasons back into Jellyfin's <c>TranscodeReason</c> names.
/// </summary>
/// <remarks>
/// <para>Original code; the meaning of Jellyfin's fields is from its model at the pinned commit and JFC-R3.</para>
/// <list type="bullet">
/// <item><description>An empty codec list in a direct-play profile means "any codec": it becomes the list of every codec the server knows.</description></item>
/// <item><description>The first <c>hls</c> transcoding profile for video (else the first for video) gives the codecs the app takes from the server.</description></item>
/// <item><description>
/// <c>LessThanEqual</c> on width, height, level, bit depth, frame rate and video bitrate, and <c>EqualsAny</c> on the video
/// profile, become codec limits (device-wide when the codec profile names no codec); <c>EqualsAny</c> on
/// <c>VideoRangeType</c> sets the HDR formats. Without a range condition every HDR format is allowed, as in Jellyfin.
/// </description></item>
/// <item><description>Subtitle formats the app takes <c>Embed</c>ded are the ones it draws itself; anything else is burned in.</description></item>
/// <item><description>Conditions Stratos cannot express (codec-specific audio channels, <c>NotEquals</c>, <c>IsAnamorphic</c>, …) are ignored.</description></item>
/// </list>
/// </remarks>
internal static class CompatDeviceProfiles
{
    private static readonly string[] _anyVideo = ["h264", "hevc", "av1", "vp8", "vp9", "mpeg2video", "mpeg4", "vc1", "msmpeg4v3", "wmv3", "mjpeg"];

    private static readonly string[] _anyAudio =
        ["aac", "mp3", "mp2", "ac3", "eac3", "dts", "truehd", "flac", "alac", "opus", "vorbis", "pcm_s16le", "pcm_s24le", "wmav2"];

    private static readonly Dictionary<string, string> _codecAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["h265"] = "hevc",
        ["dca"] = "dts",
        ["mpeg2"] = "mpeg2video",
    };

    private static readonly Dictionary<string, string> _containerAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mpegts"] = "ts",
        ["matroska"] = "mkv",
    };

    private static readonly Dictionary<string, string> _subtitleAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["srt"] = "subrip",
        ["vtt"] = "webvtt",
        ["pgssub"] = "hdmv_pgs_subtitle",
        ["pgs"] = "hdmv_pgs_subtitle",
        ["dvdsub"] = "dvd_subtitle",
        ["dvbsub"] = "dvb_subtitle",
    };

    private static readonly Dictionary<string, string> _reasons = new(StringComparer.Ordinal)
    {
        [PlaybackReasons.ContainerNotSupported] = "ContainerNotSupported",
        [PlaybackReasons.VideoCodecNotSupported] = "VideoCodecNotSupported",
        [PlaybackReasons.VideoProfileNotSupported] = "VideoProfileNotSupported",
        [PlaybackReasons.VideoLevelNotSupported] = "VideoLevelNotSupported",
        [PlaybackReasons.VideoResolutionNotSupported] = "VideoResolutionNotSupported",
        [PlaybackReasons.VideoBitDepthNotSupported] = "VideoBitDepthNotSupported",
        [PlaybackReasons.VideoFrameRateNotSupported] = "VideoFramerateNotSupported",
        [PlaybackReasons.HdrFormatNotSupported] = "VideoRangeTypeNotSupported",
        [PlaybackReasons.AudioCodecNotSupported] = "AudioCodecNotSupported",
        [PlaybackReasons.AudioChannelsNotSupported] = "AudioChannelsNotSupported",
        [PlaybackReasons.BitrateTooHigh] = "ContainerBitrateExceedsLimit",
        [PlaybackReasons.SubtitleFormatNotSupported] = "SubtitleCodecNotSupported",
    };

    /// <summary>Converts the app's request into Stratos' playback request.</summary>
    /// <param name="body">The request body with the device profile.</param>
    /// <param name="maxStreamingBitrate">The <c>maxStreamingBitrate</c> query value, when the app sent it there.</param>
    /// <param name="startTimeTicks">The <c>startTimeTicks</c> query value.</param>
    /// <param name="audioStreamIndex">The <c>audioStreamIndex</c> query value.</param>
    /// <param name="subtitleStreamIndex">The <c>subtitleStreamIndex</c> query value.</param>
    /// <returns>The request for <see cref="PlaybackDecider"/>.</returns>
    public static PlaybackInfoRequest ToRequest(PlaybackInfoDto body, long? maxStreamingBitrate, long? startTimeTicks, int? audioStreamIndex, int? subtitleStreamIndex)
    {
        ArgumentNullException.ThrowIfNull(body);
        var device = body.DeviceProfile ?? new JellyfinDeviceProfile();
        var bitrate = body.MaxStreamingBitrate ?? maxStreamingBitrate;
        var ticks = body.StartTimeTicks ?? startTimeTicks;
        var subtitle = body.SubtitleStreamIndex ?? subtitleStreamIndex;
        return new PlaybackInfoRequest(
            ToProfile(device, body.EnableDirectPlay ?? true, body.MaxAudioChannels),
            ticks is > 0 ? ticks.Value / 10_000 : null,
            body.AudioStreamIndex ?? audioStreamIndex,
            subtitle is >= 0 ? subtitle : null,
            bitrate is > 0 ? bitrate : null);
    }

    /// <summary>Converts a Jellyfin device profile.</summary>
    /// <param name="device">The app's profile.</param>
    /// <param name="enableDirectPlay">Whether the app allows direct play at all.</param>
    /// <param name="maxAudioChannels">The app's channel limit from the request body, if any.</param>
    /// <returns>Stratos' profile.</returns>
    public static DeviceProfileDto ToProfile(JellyfinDeviceProfile device, bool enableDirectPlay, int? maxAudioChannels)
    {
        ArgumentNullException.ThrowIfNull(device);

        var directPlay = !enableDirectPlay ? [] : (device.DirectPlayProfiles ?? [])
            .Where(each => !string.IsNullOrWhiteSpace(each.Container) && each.Type is null or "Video" or "Audio")
            .Select(each => new DirectPlayProfileDto(
                [.. Split(each.Container).Select(Container)],
                each.Type == "Audio" ? [] : Codecs(each.VideoCodec, _anyVideo),
                Codecs(each.AudioCodec, _anyAudio)))
            .ToArray();

        var transcoding = (device.TranscodingProfiles ?? []).Where(each => each.Type is null or "Video").ToArray();
        var hls = transcoding.FirstOrDefault(each => string.Equals(each.Protocol, "hls", StringComparison.OrdinalIgnoreCase)) ?? transcoding.FirstOrDefault();

        var limits = new Dictionary<string, CodecLimitDto>(StringComparer.OrdinalIgnoreCase);
        var global = new CodecLimitDto("*");
        IReadOnlyList<HdrFormat>? hdr = null;
        int? channels = maxAudioChannels;
        foreach (var codecProfile in device.CodecProfiles ?? [])
        {
            foreach (var condition in codecProfile.Conditions ?? [])
            {
                if (codecProfile.Type == "VideoAudio" && condition is { Property: "AudioChannels", Condition: "LessThanEqual" } && string.IsNullOrWhiteSpace(codecProfile.Codec))
                {
                    channels = Min(channels, Int(condition.Value));
                }

                if (codecProfile.Type != "Video")
                {
                    continue;
                }

                if (condition is { Property: "VideoRangeType", Condition: "EqualsAny" or "Equals" })
                {
                    hdr = RangeTypes(condition.Value);
                    continue;
                }

                var codecs = Split(codecProfile.Codec).Select(Codec).ToArray();
                if (codecs.Length == 0)
                {
                    global = Apply(global, condition);
                }

                foreach (var codec in codecs)
                {
                    limits[codec] = Apply(limits.GetValueOrDefault(codec) ?? new CodecLimitDto(codec), condition);
                }
            }
        }

        channels = Min(channels, Int(hls?.MaxAudioChannels));
        return new DeviceProfileDto
        {
            Name = string.IsNullOrWhiteSpace(device.Name) ? "jellyfin-app" : device.Name,
            DirectPlay = directPlay,
            TranscodeVideoCodecs = hls is null ? ["h264"] : Codecs(hls.VideoCodec, ["h264"]),
            TranscodeAudioCodecs = hls is null ? ["aac"] : Codecs(hls.AudioCodec, ["aac"]),
            CodecLimits = [.. limits.Values.Select(limit => Merge(limit, global))],
            HdrFormats = hdr ?? [HdrFormat.Hdr10, HdrFormat.Hdr10Plus, HdrFormat.Hlg, HdrFormat.DolbyVision],
            SubtitleFormats = [.. (device.SubtitleProfiles ?? [])
                .Where(each => string.Equals(each.Method, "Embed", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(each.Format))
                .Select(each => _subtitleAliases.GetValueOrDefault(each.Format!.Trim(), each.Format.Trim().ToLowerInvariant()))
                .Distinct(StringComparer.Ordinal)],
            ExternalSubtitleFormats = [.. CompatSubtitleDelivery.ExternalFormats(device)],
            MaxWidth = global.MaxWidth,
            MaxHeight = global.MaxHeight,
            MaxBitrate = device.MaxStreamingBitrate is > 0 ? device.MaxStreamingBitrate : null,
            MaxAudioChannels = channels,
        };
    }

    /// <summary>Converts the decision's reasons into Jellyfin's <c>TranscodeReason</c> names; an unknown one is left out.</summary>
    /// <param name="reasons">Stratos' reason codes.</param>
    /// <returns>Jellyfin's names.</returns>
    public static IReadOnlyList<string> ToTranscodeReasons(IEnumerable<string> reasons) =>
        [.. reasons.Select(reason => _reasons.GetValueOrDefault(reason)).OfType<string>().Distinct(StringComparer.Ordinal)];

    private static CodecLimitDto Apply(CodecLimitDto limit, JellyfinProfileCondition condition)
    {
        if (condition.Condition == "EqualsAny" && condition.Property == "VideoProfile")
        {
            return limit with { Profiles = [.. (condition.Value ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] };
        }

        if (condition.Condition != "LessThanEqual")
        {
            return limit;
        }

        return condition.Property switch
        {
            "Width" => limit with { MaxWidth = Min(limit.MaxWidth, Int(condition.Value)) },
            "Height" => limit with { MaxHeight = Min(limit.MaxHeight, Int(condition.Value)) },
            "VideoLevel" => limit with { MaxLevel = Min(limit.MaxLevel, Int(condition.Value)) },
            "VideoBitDepth" => limit with { MaxBitDepth = Min(limit.MaxBitDepth, Int(condition.Value)) },
            "VideoFramerate" => limit with { MaxFrameRate = double.TryParse(condition.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) ? rate : limit.MaxFrameRate },
            "VideoBitrate" => limit with { MaxBitrate = long.TryParse(condition.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bits) ? bits : limit.MaxBitrate },
            _ => limit,
        };
    }

    private static CodecLimitDto Merge(CodecLimitDto limit, CodecLimitDto global) => limit with
    {
        MaxWidth = Min(limit.MaxWidth, global.MaxWidth),
        MaxHeight = Min(limit.MaxHeight, global.MaxHeight),
        MaxLevel = limit.MaxLevel,
        MaxBitDepth = Min(limit.MaxBitDepth, global.MaxBitDepth),
        MaxFrameRate = limit.MaxFrameRate ?? global.MaxFrameRate,
        MaxBitrate = limit.MaxBitrate ?? global.MaxBitrate,
    };

    private static List<HdrFormat> RangeTypes(string? value)
    {
        var formats = new List<HdrFormat>();
        foreach (var type in (value ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Jellyfin's DOVIWith… types mean a fallback layer the app plays: Stratos' probe does not tell them apart yet.
            HdrFormat? format = type.ToUpperInvariant() switch
            {
                "HDR10" => HdrFormat.Hdr10,
                "HDR10PLUS" => HdrFormat.Hdr10Plus,
                "HLG" => HdrFormat.Hlg,
                "DOVI" => HdrFormat.DolbyVision,
                _ => null,
            };
            if (format is { } known && !formats.Contains(known))
            {
                formats.Add(known);
            }
        }

        return formats;
    }

    private static IReadOnlyList<string> Codecs(string? list, IReadOnlyList<string> whenEmpty)
    {
        var codecs = Split(list).Select(Codec).Distinct(StringComparer.Ordinal).ToArray();
        return codecs.Length > 0 ? codecs : whenEmpty;
    }

    private static string Codec(string name) => _codecAliases.GetValueOrDefault(name, name.ToLowerInvariant());

    private static string Container(string name) => ContainerNames.Normalize(_containerAliases.GetValueOrDefault(name, name));

    private static string[] Split(string? list) =>
        (list ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int? Int(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static int? Min(int? a, int? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);
}
