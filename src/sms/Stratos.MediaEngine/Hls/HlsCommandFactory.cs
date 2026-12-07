// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Streaming.Decisions;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Hls;

/// <summary>
/// Builds the FFmpeg command of one HLS run (STR-03.2–03.5): fragmented-MP4 segments of a fixed length, numbered from
/// the run's first segment, so a seek far ahead starts a new run at that segment and the segments still line up.
/// </summary>
/// <remarks>
/// <para>Measured with FFmpeg 6.1.1 (2026-10-17):</para>
/// <list type="bullet">
/// <item><description>
/// <b>Video re-encoded:</b> the file is read from the segment's time (<c>-ss</c> before the input), keyframes are forced
/// every segment length on the output's own clock, and <c>-output_ts_offset</c> puts the timestamps back on the file's
/// clock: every segment is exactly one segment long and starts at its time. (With <c>-copyts</c> instead, the muxer's
/// first cut lands late: a 10 s and a 2 s segment instead of two of 6 s.)
/// </description></item>
/// <item><description>
/// <b>Video copied:</b> segments can only start at the file's keyframes, so <c>-copyts</c> keeps the file's own
/// timestamps; the input seek lands on the keyframe before the segment's time. Segment numbers then match the time only
/// as well as the file's keyframes allow (a known limit of this baseline; keyframe-aware playlists are a follow-up).
/// </description></item>
/// <item><description>
/// <c>file:</c> outputs work with the HLS muxer (ENG-02's open question): <c>init.mp4</c> and the segments are written
/// next to the playlist, and the playlist names them without the prefix.
/// </description></item>
/// </list>
/// </remarks>
public static class HlsCommandFactory
{
    /// <summary>The name of the playlist FFmpeg writes; the server serves its own, and reads this one to see which segments are done.</summary>
    public const string FfmpegPlaylistName = "ffmpeg.m3u8";

    /// <summary>The name of the fMP4 initialization segment.</summary>
    public const string InitName = "init.mp4";

    /// <summary>The longest segment length the factory accepts.</summary>
    public const long MaxSegmentMs = 30_000;

    private const long DefaultAudioBitratePerChannel = 64_000;
    private const long MaxAudioBitrate = 640_000;
    private const long MinVideoBitrate = 300_000;

    /// <summary>Gets the file name of a segment.</summary>
    /// <param name="index">The segment number.</param>
    /// <returns><c>segment-{index}.m4s</c>.</returns>
    public static string SegmentName(int index) => string.Create(CultureInfo.InvariantCulture, $"segment-{index}.m4s");

    /// <summary>Builds the command.</summary>
    /// <param name="job">The run.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="job"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown for a plan without video and audio, a direct-play plan, or a segment length out of range.</exception>
    public static FfmpegCommand Build(HlsJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var decision = job.Decision;
        if (decision.Video == StreamAction.None && decision.Audio == StreamAction.None)
        {
            throw new ArgumentException("An HLS run needs a video or an audio stream.", nameof(job));
        }

        if (job.SegmentMs is <= 0 or > MaxSegmentMs || job.StartSegment < 0 || !Path.IsPathFullyQualified(job.WorkDirectory))
        {
            throw new ArgumentException("The segment length is 1 ms to 30 s, the first segment 0 or more, and the directory absolute.", nameof(job));
        }

        var startMs = job.StartSegment * job.SegmentMs;
        var segmentSeconds = Seconds(job.SegmentMs);
        var copyVideo = decision.Video == StreamAction.Copy;
        var overlay = decision.BurnInSubtitles && decision.Video == StreamAction.Transcode && decision.SubtitleStreamIndex is not null;
        // Software HEVC (the 2160p tiers): the GPU paths here are H.264 only, so no GPU encode and no GPU filters.
        var hardware = decision.Video == StreamAction.Transcode && !IsHevc(decision) ? job.Hardware : null;

        // Decoding on the GPU leaves the frames there, so only a plain scale can follow; tone mapping and burn-in work on the CPU.
        var hardwareDecode = hardware is { Decode: true, Backend: HlsHardwareBackend.Vaapi } && !overlay && !job.ToneMapHdr;

        var builder = new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
            .LogLevel(FfmpegLogLevel.Error)
            .Overwrite()
            .Input(job.Input, input =>
            {
                if (hardware is not null)
                {
                    foreach (var device in hardware.InitDevices)
                    {
                        input.Option("-init_hw_device", device);
                    }

                    if (hardwareDecode)
                    {
                        input.Option("-hwaccel", hardware.HwAccel).Option("-hwaccel_device", HlsHardware.DeviceName).Option("-hwaccel_output_format", hardware.HwAccel);
                    }
                }

                if (startMs > 0)
                {
                    input.SeekMs(startMs);

                    // A copied video starts at the key frame before the segment's time; the audio must start there too,
                    // or the sound runs ahead by up to one key frame interval (films were out of sync on Tizen).
                    if (copyVideo)
                    {
                        input.NoAccurateSeek();
                    }
                }
            });

        if (overlay)
        {
            // Image subtitles (PGS, DVD) are drawn onto the video before it is scaled.
            builder.FilterComplex(new FilterGraph(
                new FilterChain(new Filter("overlay")).From(Specifier(decision.VideoStreamIndex, 'v')).From(Specifier(decision.SubtitleStreamIndex, 's')).To("burned"),
                new FilterChain([.. VideoFilters(job, hardware, hardwareDecode)]).From("burned").To("video")));
        }

        return builder.Output(MediaOutput.ToFile(Path.Combine(job.WorkDirectory, FfmpegPlaylistName)), output =>
        {
            if (decision.Video != StreamAction.None)
            {
                if (overlay)
                {
                    output.MapLabel("video");
                }
                else
                {
                    MapStream(output, decision.VideoStreamIndex, StreamKind.Video);
                }
            }

            if (decision.Audio != StreamAction.None)
            {
                MapStream(output, decision.AudioStreamIndex, StreamKind.Audio);
            }

            output.Option("-map_metadata", "-1").Option("-map_chapters", "-1").NoSubtitles();
            Video(output, job, overlay, hardware, hardwareDecode);
            Audio(output, job);

            if (copyVideo)
            {
                output.Flag("-copyts");
            }
            else if (startMs > 0)
            {
                output.Option("-output_ts_offset", Seconds(startMs));
            }

            output.Option("-max_muxing_queue_size", "2048")
                .Format("hls")
                .Option("-hls_time", segmentSeconds)
                .Option("-hls_playlist_type", "event")
                .Option("-hls_list_size", "0")
                .Option("-hls_segment_type", "fmp4")
                .Option("-hls_fmp4_init_filename", InitName)
                .Option("-hls_segment_filename", "file:" + Path.Combine(job.WorkDirectory, "segment-%d.m4s"))
                .Option("-start_number", job.StartSegment.ToString(CultureInfo.InvariantCulture));
        }).Build();
    }

    private static void MapStream(FfmpegOutputBuilder output, int? index, StreamKind kind)
    {
        // No index: the plan was made without a probe; the file's first stream of the kind, if it has one.
        if (index is { } absolute)
        {
            output.Map(0, streamIndex: absolute);
        }
        else
        {
            output.Map(0, kind, 0, optional: true);
        }
    }

    private static bool IsHevc(PlaybackDecision decision) =>
        string.Equals(decision.VideoCodec, "hevc", StringComparison.OrdinalIgnoreCase);

    private static void Video(FfmpegOutputBuilder output, HlsJob job, bool overlay, HlsHardware? hardware, bool hardwareDecode)
    {
        var decision = job.Decision;
        switch (decision.Video)
        {
            case StreamAction.None:
                output.NoVideo();
                return;
            case StreamAction.Copy:
                output.VideoCodec(FfmpegCodec.Copy);

                // Apple's players and some TVs want HEVC in MP4 tagged hvc1, not hev1.
                if (string.Equals(decision.VideoCodec, "hevc", StringComparison.OrdinalIgnoreCase))
                {
                    output.Option("-tag:v", "hvc1");
                }

                return;
        }

        var hevc = IsHevc(decision);
        if (!overlay && VideoFilters(job, hardware, hardwareDecode) is { Count: > 0 } filters)
        {
            output.VideoFilter(new FilterGraph(new FilterChain([.. filters])));
        }

        if (hevc)
        {
            // The ladder's 2160p tiers: software HEVC (the hardware encoders in use here are H.264 only).
            output.VideoCodec(new FfmpegCodec("libx265"))
                .Option("-preset", "veryfast")
                .Option("-profile:v", "main")
                .Option("-force_key_frames", "expr:gte(t,n_forced*" + Seconds(job.SegmentMs) + ")")
                .Option("-sc_threshold:v", "0");
        }
        else if (hardware is not null)
        {
            output.Option("-filter_hw_device", HlsHardware.DeviceName)
                .VideoCodec(new FfmpegCodec(hardware.Encoder))
                .Option("-profile:v", "high")
                .Option("-force_key_frames", "expr:gte(t,n_forced*" + Seconds(job.SegmentMs) + ")");
            if (hardware.Backend == HlsHardwareBackend.Qsv)
            {
                // Without forced_idr the QSV encoder ignores the forced keyframes and cuts one long segment.
                output.Option("-preset", "veryfast").Option("-forced_idr", "1");
            }
        }
        else
        {
            output.VideoCodec(FfmpegCodec.Libx264)
                .Option("-preset", "veryfast")
                .Option("-profile:v", "high")
                .Option("-force_key_frames", "expr:gte(t,n_forced*" + Seconds(job.SegmentMs) + ")")
                .Option("-sc_threshold:v", "0");
        }

        if (decision.TargetBitrateBps is { } target)
        {
            // The tier's target, but never above what the source video had (re-encoding does not need more).
            var budget = Math.Max(MinVideoBitrate, target - AudioBitrate(job));
            var video = Math.Max(MinVideoBitrate, job.SourceVideoBitrate is > 0 ? Math.Min(budget, job.SourceVideoBitrate.Value) : budget);
            output.VideoBitrate(video).Option("-maxrate:v", Bits(video * 3 / 2)).Option("-bufsize:v", Bits(video * 2));
        }
        else if (decision.MaxBitrate is { } cap)
        {
            var budget = Math.Max(MinVideoBitrate, cap - AudioBitrate(job));
            var video = Math.Max(MinVideoBitrate, HlsBitrateLadder.TargetFor(budget, job.SourceVideoBitrate, job.SourceVideoHeight, decision.MaxHeight));
            output.VideoBitrate(video).Option("-maxrate:v", Bits(video)).Option("-bufsize:v", Bits(video * 2));
        }
        else if (hardware is null)
        {
            output.Option("-crf", "22");
        }
        else if (hardware.Backend == HlsHardwareBackend.Qsv)
        {
            output.Option("-global_quality", "23");
        }
        else
        {
            output.Option("-qp", "23");
        }
    }

    /// <summary>Names the video encoder a job uses, for the log: <c>copy</c>, <c>libx264</c>, <c>h264_vaapi</c> or <c>h264_vaapi (GPU decode)</c>.</summary>
    /// <param name="job">The run.</param>
    /// <returns>The description.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="job"/> is <c>null</c>.</exception>
    public static string DescribeVideo(HlsJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job.Decision.Video switch
        {
            StreamAction.None => "none",
            StreamAction.Copy => "copy",
            _ when !IsHevc(job.Decision) && job.Hardware is { } hardware => hardware.Decode && !job.ToneMapHdr && !(job.Decision.BurnInSubtitles && job.Decision.SubtitleStreamIndex is not null)
                ? $"{hardware.Encoder} (GPU decode)"
                : hardware.Encoder,
            _ => FfmpegCodec.Libx264.Name,
        };
    }

    private static List<Filter> VideoFilters(HlsJob job, HlsHardware? hardware, bool hardwareDecode)
    {
        var filters = new List<Filter>();
        if (hardwareDecode)
        {
            // The frames stay on the GPU: scale there and hand NV12 to the encoder.
            var scale = new Filter("scale_vaapi");
            var (limitWidth, limitHeight) = (job.Decision.MaxWidth, job.Decision.MaxHeight);
            if (limitWidth is not null || limitHeight is not null)
            {
                scale = scale.With("w", limitWidth is { } w ? $"min(iw,{w})" : "-2")
                    .With("h", limitHeight is { } h ? $"min(ih,{h})" : "-2");
                if (limitWidth is not null && limitHeight is not null)
                {
                    scale = scale.With("force_original_aspect_ratio", "decrease").With("force_divisible_by", 2);
                }
            }

            filters.Add(scale.With("format", "nv12"));
            return filters;
        }

        if (job.ToneMapHdr)
        {
            // HDR to SDR in software (zscale needs FFmpeg with libzimg, as the distribution builds have).
            filters.Add(new Filter("zscale").With("t", "linear").With("npl", 100));
            filters.Add(new Filter("format").With("pix_fmts", "gbrpf32le"));
            filters.Add(new Filter("zscale").With("p", "bt709"));
            filters.Add(new Filter("tonemap").With("tonemap", "hable").With("desat", 0));
            filters.Add(new Filter("zscale").With("t", "bt709").With("m", "bt709").With("r", "tv"));
        }

        var (width, height) = (job.Decision.MaxWidth, job.Decision.MaxHeight);
        if (width is { } maxWidth && height is { } maxHeight)
        {
            filters.Add(new Filter("scale")
                .With("w", $"min(iw,{maxWidth})")
                .With("h", $"min(ih,{maxHeight})")
                .With("force_original_aspect_ratio", "decrease")
                .With("force_divisible_by", 2));
        }
        else if (width is { } onlyWidth)
        {
            filters.Add(new Filter("scale").With("w", $"min(iw,{onlyWidth})").With("h", "-2"));
        }
        else if (height is { } onlyHeight)
        {
            filters.Add(new Filter("scale").With("w", "-2").With("h", $"min(ih,{onlyHeight})"));
        }

        if (hardware is not null)
        {
            // 8-bit 4:2:0 in the GPU's own frames (QSV needs a pool size, hence the extra frames).
            filters.Add(new Filter("format").With("pix_fmts", "nv12"));
            filters.Add(hardware.Backend == HlsHardwareBackend.Qsv ? new Filter("hwupload").With("extra_hw_frames", 64) : new Filter("hwupload"));
            return filters;
        }

        // 8-bit 4:2:0: what every H.264 decoder plays.
        filters.Add(new Filter("format").With("pix_fmts", "yuv420p"));
        return filters;
    }

    private static void Audio(FfmpegOutputBuilder output, HlsJob job)
    {
        var decision = job.Decision;
        switch (decision.Audio)
        {
            case StreamAction.None:
                output.NoAudio();
                return;
            case StreamAction.Copy:
                output.AudioCodec(FfmpegCodec.Copy);
                return;
        }

        output.AudioCodec(AudioEncoder(decision.AudioCodec));
        if (Channels(job) is { } channels)
        {
            output.AudioChannels(channels);
        }

        if (!string.Equals(decision.AudioCodec, "flac", StringComparison.OrdinalIgnoreCase))
        {
            output.AudioBitrate(AudioBitrate(job));
        }
    }

    private static int? Channels(HlsJob job) =>
        job.Decision.MaxAudioChannels is { } max && (job.SourceAudioChannels is null || job.SourceAudioChannels > max)
            ? max
            : job.SourceAudioChannels;

    private static long AudioBitrate(HlsJob job) =>
        Math.Min(MaxAudioBitrate, DefaultAudioBitratePerChannel * Math.Max(2, Channels(job) ?? 2));

    private static FfmpegCodec AudioEncoder(string? codec) => codec?.ToLowerInvariant() switch
    {
        null or "aac" => FfmpegCodec.Aac,
        "mp3" => new FfmpegCodec("libmp3lame"),
        "opus" => new FfmpegCodec("libopus"),
        var other => new FfmpegCodec(other),
    };

    private static string Specifier(int? index, char kind) =>
        index is { } absolute ? "0:" + absolute.ToString(CultureInfo.InvariantCulture) : "0:" + kind + ":0";

    private static string Seconds(long milliseconds) =>
        (milliseconds / 1000m).ToString("0.###", CultureInfo.InvariantCulture);

    private static string Bits(long bits) => bits.ToString(CultureInfo.InvariantCulture);
}
