// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk.Playback;

namespace Stratos.MediaEngine.Probing;

/// <summary>
/// Turns the JSON of <c>ffprobe -show_format -show_streams -show_chapters</c> into a <see cref="MediaInfo"/> (ENG-03).
/// </summary>
/// <remarks>
/// <para>
/// ffprobe writes numbers as strings (<c>"duration": "3.021000"</c>) and leaves out what it does not know, so every
/// read is tolerant: a missing or unreadable member is <c>null</c>, never an error. Only JSON that is not an ffprobe
/// document is an error. A stream that Core would refuse (a codec name with a space, say) is left out; the rest stays.
/// </para>
/// <para>
/// <b>Dynamic range</b> (video streams): Dolby Vision when a <c>DOVI configuration record</c> is attached, else HDR10+ when
/// the HDR10+ side data is there, else by the transfer characteristic (<c>smpte2084</c> → HDR10, <c>arib-std-b67</c> → HLG),
/// else SDR. HDR10+ is only visible when ffprobe was run with frame data; from the stream header alone it reads as HDR10.
/// </para>
/// <para>
/// <b>Bitrate</b> of a stream: ffprobe's <c>bit_rate</c>, else Matroska's <c>BPS</c> statistics tag. A Matroska file with
/// neither (common: ffprobe gives no per-stream rate for MKV) gets, for its one video stream, the overall bitrate less the
/// audio streams' rates, so playback decisions and the API see a real number instead of none.
/// </para>
/// </remarks>
public static class FfprobeParser
{
    /// <summary>Reads the JSON ffprobe wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The file's description, or <see cref="FfmpegErrors.Failed(int)"/> when the text is not ffprobe's JSON.</returns>
    public static Result<MediaInfo> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return FfmpegErrors.Failed(0);
            }

            var format = Child(root, "format");
            var overall = Number(Text(format, "bit_rate")) is > 0 and var formatRate ? formatRate : (long?)null;
            var raw = Items(root, "streams").ToArray();
            var videoFallback = VideoBitrateFromOverall(raw, overall);
            var streams = raw
                .Select(each => ReadStream(each, Text(each, "codec_type") == "video" ? videoFallback : null))
                .OfType<ParsedStream>()
                .ToArray();
            var duration = Seconds(Text(format, "duration")) ?? streams.Select(each => each.Duration).Max();
            return new MediaInfo(
                Text(format, "format_name"),
                duration,
                overall,
                [.. streams.Select(each => each.Probed)],
                [.. Items(root, "chapters").Select(ReadChapter).OfType<MediaChapter>().Select((chapter, index) => chapter with { Index = index })]);
        }
        catch (JsonException)
        {
            return FfmpegErrors.Failed(0);
        }
    }

    /// <summary>
    /// The bitrate of a stream as the file states it: ffprobe's own <c>bit_rate</c> (MP4 and most containers), else the
    /// <c>BPS</c> statistics tag that mkvmerge writes into Matroska files (<c>BPS-eng</c> in older files).
    /// </summary>
    private static long? StatedBitrate(JsonElement stream)
    {
        var tags = Child(stream, "tags");
        return new[] { Text(stream, "bit_rate"), Text(tags, "BPS"), Text(tags, "BPS-eng") }
            .Select(Number)
            .FirstOrDefault(each => each is > 0);
    }

    /// <summary>
    /// For a file whose only video stream states no bitrate (a Matroska file without statistics tags): the file's overall
    /// bitrate less what every other stream states. <c>null</c> when that cannot be worked out honestly: no overall rate,
    /// more than one video stream, an audio stream without a bitrate, or a remainder that is not positive.
    /// </summary>
    private static long? VideoBitrateFromOverall(JsonElement[] streams, long? overall)
    {
        var videos = streams
            .Where(each => Text(each, "codec_type") == "video" && Integer(Child(each, "disposition"), "attached_pic") != 1)
            .ToArray();
        if (overall is not { } total || videos.Length != 1 || StatedBitrate(videos[0]) is not null)
        {
            return null;
        }

        var audio = streams.Where(each => Text(each, "codec_type") == "audio").Select(StatedBitrate).ToArray();
        if (audio.Any(each => each is null))
        {
            return null;
        }

        var rest = total - audio.Sum(each => each!.Value);
        return rest > 0 ? rest : null;
    }

    private static ParsedStream? ReadStream(JsonElement stream, long? bitrateFallback)
    {
        var kind = Text(stream, "codec_type") switch
        {
            "video" => MediaStreamKind.Video,
            "audio" => MediaStreamKind.Audio,
            "subtitle" => MediaStreamKind.Subtitle,
            _ => (MediaStreamKind?)null,
        };
        if (kind is not { } streamKind || Integer(stream, "index") is not { } index)
        {
            return null;
        }

        var disposition = Child(stream, "disposition");
        var tags = Child(stream, "tags");
        var isVideo = streamKind == MediaStreamKind.Video;
        var isAudio = streamKind == MediaStreamKind.Audio;
        var dolby = isVideo ? DolbyVisionProfile(stream) : null;
        var language = Text(tags, "language")?.Trim();
        var attached = Integer(disposition, "attached_pic") == 1;

        var created = MediaStream.Create(
            index,
            streamKind,
            Text(stream, "codec_name"),
            profile: Text(stream, "profile"),
            level: Integer(stream, "level") is > 0 and var level ? level : null,
            bitrate: StatedBitrate(stream) ?? bitrateFallback,
            language: string.Equals(language, "und", StringComparison.OrdinalIgnoreCase) ? null : language,
            title: Text(tags, "title"),
            isDefault: Integer(disposition, "default") == 1,
            isForced: streamKind == MediaStreamKind.Subtitle && Integer(disposition, "forced") == 1,
            width: isVideo ? Positive(Integer(stream, "width")) : null,
            height: isVideo ? Positive(Integer(stream, "height")) : null,
            frameRate: isVideo ? FrameRate(stream) : null,
            bitDepth: isVideo ? BitDepth(stream) : null,
            hdr: isVideo ? DynamicRange(stream, dolby is not null) : null,
            channels: isAudio ? Positive(Integer(stream, "channels")) : null,
            sampleRate: isAudio ? Positive(Number(Text(stream, "sample_rate")) is { } rate ? (int)Math.Min(rate, int.MaxValue) : null) : null,
            colorPrimaries: isVideo ? KnownText(stream, "color_primaries") : null,
            colorTransfer: isVideo ? KnownText(stream, "color_transfer") : null,
            colorMatrix: isVideo ? KnownText(stream, "color_space") : null,
            colorRange: isVideo ? ColorRange(stream) : null,
            chromaSubsampling: isVideo ? ChromaSubsampling(Text(stream, "pix_fmt")) : null,
            codecTag: isVideo ? CodecTag(Text(stream, "codec_tag_string")) : null,
            referenceFrames: isVideo && Integer(stream, "refs") is >= 0 and var refs ? refs : null,
            channelLayout: isAudio ? KnownText(stream, "channel_layout") : null);
        if (created.IsFailure)
        {
            return null;
        }

        var probed = new ProbedTrack(
            created.Value,
            isAudio ? Text(stream, "channel_layout") : null,
            dolby,
            isVideo ? Rotation(stream, tags) : null,
            isVideo && Text(stream, "field_order") is { } order && order is not ("progressive" or "unknown"),
            attached);
        return new ParsedStream(probed, Seconds(Text(stream, "duration")));
    }

    private static MediaChapter? ReadChapter(JsonElement chapter)
    {
        if (Seconds(Text(chapter, "start_time")) is not { } start || Seconds(Text(chapter, "end_time")) is not { } end || end < start)
        {
            return null;
        }

        return new MediaChapter(0, start, end, Text(Child(chapter, "tags"), "title"));
    }

    // The dynamic range of a video stream (see the remarks of the class).
    private static HdrFormat DynamicRange(JsonElement stream, bool hasDolbyVision)
    {
        if (hasDolbyVision)
        {
            return HdrFormat.DolbyVision;
        }

        if (Items(stream, "side_data_list").Any(data => Text(data, "side_data_type")?.Contains("HDR10+", StringComparison.OrdinalIgnoreCase) == true
            || Text(data, "side_data_type")?.Contains("SMPTE2094-40", StringComparison.OrdinalIgnoreCase) == true))
        {
            return HdrFormat.Hdr10Plus;
        }

        return Text(stream, "color_transfer") switch
        {
            "smpte2084" => HdrFormat.Hdr10,
            "arib-std-b67" => HdrFormat.Hlg,
            _ => HdrFormat.Sdr,
        };
    }

    private static int? DolbyVisionProfile(JsonElement stream) => Items(stream, "side_data_list")
        .Where(data => Text(data, "side_data_type")?.Contains("DOVI", StringComparison.OrdinalIgnoreCase) == true)
        .Select(data => Integer(data, "dv_profile"))
        .FirstOrDefault(profile => profile is not null);

    // Rotation in degrees clockwise (0 to 359) that a player applies, none when 0. ffprobe's display-matrix 'rotation' is
    // counter-clockwise, so it is negated; the old 'rotate' tag is already clockwise.
    private static int? Rotation(JsonElement stream, JsonElement tags)
    {
        var matrix = Items(stream, "side_data_list").Select(data => Integer(data, "rotation")).FirstOrDefault(each => each is not null);
        var clockwise = matrix is { } counter ? -counter : Integer(tags, "rotate");
        if (clockwise is not { } value)
        {
            return null;
        }

        var normal = ((value % 360) + 360) % 360;
        return normal == 0 ? null : normal;
    }

    // Prefers the average rate (what the file plays at); 'r_frame_rate' is the fallback and is wrong for variable rates.
    private static double? FrameRate(JsonElement stream) =>
        Fraction(Text(stream, "avg_frame_rate")) ?? Fraction(Text(stream, "r_frame_rate"));

    private static double? Fraction(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var parts = text.Split('/');
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator)
            || denominator == 0
            || numerator <= 0)
        {
            return null;
        }

        return numerator / denominator;
    }

    // 'bits_per_raw_sample' when the file says it, else from the pixel format name (yuv420p10le → 10, yuv420p → 8).
    private static int? BitDepth(JsonElement stream)
    {
        if (Positive(Number(Text(stream, "bits_per_raw_sample")) is { } raw ? (int)Math.Min(raw, int.MaxValue) : null) is { } depth)
        {
            return depth;
        }

        if (Text(stream, "pix_fmt") is not { } format)
        {
            return null;
        }

        foreach (var candidate in new[] { 16, 14, 12, 10, 9 })
        {
            if (format.Contains(candidate.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) && !format.StartsWith("yuvj", StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return format.StartsWith("yuv", StringComparison.Ordinal) || format.StartsWith("nv", StringComparison.Ordinal) ? 8 : null;
    }

    private static int? Positive(int? value) => value is > 0 ? value : null;

    private static long? Seconds(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0 && seconds < long.MaxValue / 1000.0
            ? (long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero)
            : null;

    private static long? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= 0 && number < long.MaxValue
            ? (long)number
            : null;

    private static JsonElement Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var child) ? child : default;

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name)
    {
        var list = Child(parent, name);
        return list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(each => each.ValueKind == JsonValueKind.Object) : [];
    }

    // ffprobe writes most numbers as strings and some as JSON numbers; both read here. Text of a number is its digits.
    private static string? Text(JsonElement parent, string name) => Child(parent, name) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        _ => null,
    };

    /// <summary>The text of a field, or <c>null</c> when FFmpeg did not know it (<c>unknown</c>).</summary>
    private static string? KnownText(JsonElement parent, string name) =>
        Text(parent, name) is { } text && !string.Equals(text, "unknown", StringComparison.Ordinal) ? text : null;

    /// <summary>The colour range as the schema stores it: FFmpeg's <c>tv</c> is limited and <c>pc</c> is full.</summary>
    private static string? ColorRange(JsonElement stream) => Text(stream, "color_range") switch
    {
        "tv" => "limited",
        "pc" => "full",
        _ => null,
    };

    /// <summary>The chroma subsampling of a pixel format, such as <c>4:2:0</c> for <c>yuv420p10le</c>; <c>null</c> for a format it does not name.</summary>
    private static string? ChromaSubsampling(string? pixelFormat) => pixelFormat switch
    {
        not null when pixelFormat.StartsWith("yuv420", StringComparison.Ordinal) || pixelFormat.StartsWith("yuvj420", StringComparison.Ordinal) => "4:2:0",
        not null when pixelFormat.StartsWith("yuv422", StringComparison.Ordinal) || pixelFormat.StartsWith("yuvj422", StringComparison.Ordinal) => "4:2:2",
        not null when pixelFormat.StartsWith("yuv444", StringComparison.Ordinal) || pixelFormat.StartsWith("yuvj444", StringComparison.Ordinal) => "4:4:4",
        not null when pixelFormat.StartsWith("yuv440", StringComparison.Ordinal) => "4:4:0",
        _ => null,
    };

    /// <summary>The codec tag as the file stores it (<c>hvc1</c>); FFmpeg writes <c>[0][0][0][0]</c> when the file has none.</summary>
    private static string? CodecTag(string? tag) => string.IsNullOrWhiteSpace(tag) || tag.StartsWith('[') ? null : tag;

    private static int? Integer(JsonElement parent, string name) =>
        double.TryParse(Text(parent, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && Math.Abs(number) <= int.MaxValue
            ? (int)number
            : null;

    private sealed record ParsedStream(ProbedTrack Probed, long? Duration);
}
