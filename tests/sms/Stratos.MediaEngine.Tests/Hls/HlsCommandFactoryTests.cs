// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Hls;
using Stratos.Sdk.Playback;

namespace Stratos.MediaEngine.Tests.Hls;

/// <summary>Tests the FFmpeg command of an HLS run (STR-03): the arguments for copy, transcode, seek, limits and burn-in.</summary>
public sealed class HlsCommandFactoryTests
{
    private static readonly string _directory = Path.Combine(Path.GetTempPath(), "stratos-hls-command");
    private static readonly MediaInput _input = MediaInput.FromFile(Path.Combine(Path.GetTempPath(), "film.mkv"));

    /// <summary>
    /// Verifies a remux from the start: the video copied with <c>-copyts</c>, the audio re-encoded to AAC with the device's
    /// channel limit, fMP4 segments of the given length named from 0 into the session's directory.
    /// </summary>
    [Fact]
    public void Build_DirectStreamFromTheStart_CopiesVideoKeepsTimestampsAndWritesFmp4()
    {
        // Arrange
        var decision = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Transcode, "h264", "aac", maxChannels: 2);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 6)).Arguments;

        // Assert
        arguments.Should().NotContain("-ss");
        Pair(arguments, "-map").Should().Equal("0:0", "0:1");
        Pair(arguments, "-c:v").Should().Equal("copy");
        Pair(arguments, "-c:a").Should().Equal("aac");
        Pair(arguments, "-ac").Should().Equal("2");
        arguments.Should().Contain("-copyts").And.NotContain("-output_ts_offset");
        Pair(arguments, "-f").Should().Equal("hls");
        Pair(arguments, "-hls_time").Should().Equal("6");
        Pair(arguments, "-hls_segment_type").Should().Equal("fmp4");
        Pair(arguments, "-start_number").Should().Equal("0");
        Pair(arguments, "-hls_segment_filename").Should().Equal("file:" + Path.Combine(_directory, "segment-%d.m4s"));
        arguments[^1].Should().Be("file:" + Path.Combine(_directory, HlsCommandFactory.FfmpegPlaylistName));
    }

    /// <summary>
    /// Verifies a remux resumed at segment 5: the input seeks to 30 s without an accurate seek, so the re-encoded audio
    /// starts at the same key frame as the copied video and stays in sync.
    /// </summary>
    [Fact]
    public void Build_DirectStreamFromSegmentFive_SeeksToTheKeyFrameForEveryStream()
    {
        // Arrange
        var decision = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Transcode, "h264", "aac", maxChannels: 6);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 5, 6000, false, 6)).Arguments.ToList();

        // Assert
        Pair(arguments, "-ss").Should().Equal("30");
        arguments.IndexOf("-noaccurate_seek").Should().BePositive().And.BeLessThan(arguments.IndexOf("-i"));
        arguments.Should().Contain("-copyts");
    }

    /// <summary>
    /// Verifies a transcode that starts at segment 5: the input seeks to 30 s, keyframes are forced every segment on the
    /// output's clock, the timestamps are moved back by 30 s, the video is scaled within the limits and capped in bitrate.
    /// </summary>
    [Fact]
    public void Build_TranscodeFromSegmentFive_SeeksForcesKeyframesAndOffsetsTimestamps()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac", maxWidth: 1920, maxHeight: 1080, maxBitrate: 8_000_000);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 5, 6000, false, 6)).Arguments;

        // Assert
        Pair(arguments, "-ss").Should().Equal("30");
        arguments.ToList().IndexOf("-ss").Should().BeLessThan(arguments.ToList().IndexOf("-i"));
        Pair(arguments, "-c:v").Should().Equal("libx264");
        Pair(arguments, "-force_key_frames").Should().Equal("expr:gte(t,n_forced*6)");
        Pair(arguments, "-output_ts_offset").Should().Equal("30");
        arguments.Should().NotContain("-copyts").And.NotContain("-noaccurate_seek");
        Pair(arguments, "-vf").Single().Should().Contain("scale=").And.Contain("1920").And.EndWith(@"format=pix_fmts=\'yuv420p\'");
        Pair(arguments, "-b:v").Should().Equal((8_000_000 - 384_000).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Pair(arguments, "-c:a").Should().Equal("aac"); // GAPS #95: a re-encoded video resumed at segment 5 keeps re-encoded audio
        Pair(arguments, "-start_number").Should().Equal("5");
    }

    /// <summary>
    /// Verifies the audio bit rate is written as <c>-ab &lt;bits per second&gt;</c> (the same option as <c>-b:a</c>, GAPS #132): sme serves
    /// that spelling only, and FFmpeg writes the same output for both. A stereo AC-3 re-encode gets 128 kbit/s, 5.1 gets 384 kbit/s.
    /// </summary>
    [Fact]
    public void Build_AudioReencode_WritesTheBitrateAsAbInBitsPerSecond()
    {
        // Arrange
        var stereo = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Transcode, "h264", "ac3", maxChannels: 2);
        var surround = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Transcode, "h264", "ac3", maxChannels: 6);

        // Act
        var stereoArguments = HlsCommandFactory.Build(new HlsJob(_input, stereo, _directory, 0, 6000, false, 6)).Arguments;
        var surroundArguments = HlsCommandFactory.Build(new HlsJob(_input, surround, _directory, 0, 6000, false, 6)).Arguments;

        // Assert
        Pair(stereoArguments, "-c:a").Should().Equal("ac3");
        Pair(stereoArguments, "-ab").Should().Equal("128000");
        stereoArguments.Should().NotContain("-b:a");
        Pair(surroundArguments, "-ab").Should().Equal("384000");
        surroundArguments.Should().NotContain("-b:a");
    }

    /// <summary>Verifies the ladder target uses its target rate, 1.5× maxrate and 2× buffer.</summary>
    [Fact]
    public void Build_TranscodeWithQualityTarget_UsesLadderRateControl()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac") with
        {
            TargetBitrateBps = 4_000_000,
        };

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2)).Arguments;

        // Assert
        Pair(arguments, "-b:v").Should().Equal("3872000");
        Pair(arguments, "-maxrate:v").Should().Equal("5808000");
        Pair(arguments, "-bufsize:v").Should().Equal("7744000");
    }

    /// <summary>Verifies the ladder target never exceeds the source video's own bitrate.</summary>
    [Fact]
    public void Build_TranscodeWithQualityTargetAboveSource_StaysAtTheSourceBitrate()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac") with { TargetBitrateBps = 20_000_000 };

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2, SourceVideoBitrate: 3_000_000)).Arguments;

        // Assert
        Pair(arguments, "-b:v").Should().Equal("3000000");
        Pair(arguments, "-maxrate:v").Should().Equal("4500000");
    }

    /// <summary>Verifies a selected HEVC tier uses the software HEVC encoder and a supported profile.</summary>
    [Fact]
    public void Build_HevcQuality_UsesLibx265MainProfile()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "hevc", "aac") with
        {
            Quality = PlaybackQualities.P2160,
            TargetBitrateBps = 25_000_000,
        };

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2)).Arguments;

        // Assert
        Pair(arguments, "-c:v").Should().Equal("libx265");
        Pair(arguments, "-profile:v").Should().Equal("main");
    }

    /// <summary>Verifies that copied video comes with copied audio (the decider only copies audio together with copied video).</summary>
    [Fact]
    public void Build_CopiedVideoAndAudio_CopiesBoth()
    {
        // Arrange
        var decision = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Copy, "h264", "ac3");

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 6)).Arguments;

        // Assert
        Pair(arguments, "-c:v").Should().Equal("copy");
        Pair(arguments, "-c:a").Should().Equal("copy");
    }

    /// <summary>Verifies that an HDR source is tone-mapped before scaling, and copied HEVC is tagged hvc1.</summary>
    [Fact]
    public void Build_HdrTranscodeAndHevcCopy_AddTonemapAndTag()
    {
        // Act
        var hdr = HlsCommandFactory.Build(new HlsJob(_input, Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac"), _directory, 0, 6000, true, 2)).Arguments;
        var hevc = HlsCommandFactory.Build(new HlsJob(_input, Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Copy, "hevc", "aac"), _directory, 0, 6000, false, 2)).Arguments;

        // Assert
        Pair(hdr, "-vf").Single().Should().StartWith("zscale=").And.Contain(@"tonemap=tonemap=\'hable\'");
        Pair(hdr, "-crf").Should().Equal("22");
        Pair(hevc, "-tag:v").Should().Equal("hvc1");
    }

    /// <summary>Verifies that image subtitles use a stream overlay graph without embedding any user-provided text.</summary>
    [Fact]
    public void Build_BurnInImageSubtitle_OverlaysThroughFilterComplex()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Copy, "h264", "aac") with { SubtitleStreamIndex = 3, BurnInSubtitles = true };

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2)).Arguments;

        // Assert
        Pair(arguments, "-filter_complex").Single().Should().StartWith("[0:0][0:3]overlay[burned];[burned]");
        Pair(arguments, "-filter_complex").Single().Should().NotContain("drawtext").And.NotContain("subtitles=");
        Pair(arguments, "-map").Should().Equal("[video]", "0:1");
        arguments.Should().NotContain("-vf");
    }

    /// <summary>Verifies a VA-API transcode with GPU decode: the device is opened by node, the frames stay on the GPU through <c>scale_vaapi</c>, and <c>h264_vaapi</c> takes the bitrate cap.</summary>
    [Fact]
    public void Build_VaapiWithGpuDecode_KeepsFramesOnTheGpu()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac", maxWidth: 1280, maxHeight: 720, maxBitrate: 2_000_000);
        var hardware = new HlsHardware(HlsHardwareBackend.Vaapi, "/dev/dri/renderD128", true);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2, hardware)).Arguments;

        // Assert
        Pair(arguments, "-init_hw_device").Should().Equal("vaapi=hw:/dev/dri/renderD128");
        Pair(arguments, "-hwaccel").Should().Equal("vaapi");
        Pair(arguments, "-hwaccel_output_format").Should().Equal("vaapi");
        Pair(arguments, "-c:v").Should().Equal("h264_vaapi");
        Pair(arguments, "-vf").Single().Should().StartWith("scale_vaapi=").And.Contain("1280").And.Contain("720").And.Contain("format=").And.NotContain("hwupload");
        Pair(arguments, "-maxrate:v").Should().Equal("1872000");
        arguments.Should().NotContain("-preset").And.NotContain("-crf").And.NotContain("libx264");
        arguments.ToList().IndexOf("-hwaccel").Should().BeLessThan(arguments.ToList().IndexOf("-i"));
    }

    /// <summary>Verifies a selected HEVC tier stays in software even when a GPU was found: the GPU paths are H.264 only.</summary>
    [Fact]
    public void Build_HevcQualityWithGpu_StaysInSoftware()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "hevc", "aac") with { TargetBitrateBps = 25_000_000 };
        var hardware = new HlsHardware(HlsHardwareBackend.Vaapi, "/dev/dri/renderD128", true);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2, hardware)).Arguments;

        // Assert
        Pair(arguments, "-c:v").Should().Equal("libx265");
        arguments.Should().NotContain("-hwaccel").And.NotContain("-init_hw_device");
        Pair(arguments, "-vf").Single().Should().NotContain("vaapi");
    }

    /// <summary>Verifies VA-API with tone mapping: the CPU decodes and filters, then uploads NV12 frames to the encoder.</summary>
    [Fact]
    public void Build_VaapiWithToneMapping_DecodesOnTheCpuAndUploads()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac");
        var hardware = new HlsHardware(HlsHardwareBackend.Vaapi, "/dev/dri/renderD128", true);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, true, 2, hardware)).Arguments;

        // Assert
        arguments.Should().NotContain("-hwaccel");
        Pair(arguments, "-filter_hw_device").Should().Equal("hw");
        Pair(arguments, "-vf").Single().Should().EndWith("nv12\\',hwupload");
        Pair(arguments, "-qp").Should().Equal("23");
    }

    /// <summary>Verifies Quick Sync: VA-API opens the node, QSV derives from it, the CPU decodes, and the upload has extra frames for the fixed pool.</summary>
    [Fact]
    public void Build_Qsv_DerivesFromVaapiAndUploadsWithExtraFrames()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac");
        var hardware = new HlsHardware(HlsHardwareBackend.Qsv, "/dev/dri/renderD128", false);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, 2, hardware)).Arguments;

        // Assert
        Pair(arguments, "-init_hw_device").Should().Equal("vaapi=va:/dev/dri/renderD128", "qsv=hw@va");
        Pair(arguments, "-c:v").Should().Equal("h264_qsv");
        Pair(arguments, "-vf").Single().Should().Contain("hwupload=extra_hw_frames=").And.Contain("64");
        Pair(arguments, "-global_quality").Should().Equal("23");
        Pair(arguments, "-forced_idr").Should().Equal("1");
        arguments.Should().NotContain("-hwaccel");
    }

    /// <summary>Verifies that copied video ignores the GPU and that the log description names the encoder.</summary>
    [Fact]
    public void DescribeVideo_CopyAndHardwareAndSoftware_NamesTheEncoder()
    {
        // Arrange
        var hardware = new HlsHardware(HlsHardwareBackend.Vaapi, null, true);
        var copy = Plan(PlayMethod.DirectStream, StreamAction.Copy, StreamAction.Copy, "h264", "aac");
        var transcode = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Copy, "h264", "aac");

        // Act & Assert
        HlsCommandFactory.DescribeVideo(new HlsJob(_input, copy, _directory, 0, 6000, false, 2, hardware)).Should().Be("copy");
        HlsCommandFactory.DescribeVideo(new HlsJob(_input, transcode, _directory, 0, 6000, false, 2)).Should().Be("libx264");
        HlsCommandFactory.DescribeVideo(new HlsJob(_input, transcode, _directory, 0, 6000, false, 2, hardware)).Should().Be("h264_vaapi (GPU decode)");
        HlsCommandFactory.Build(new HlsJob(_input, copy, _directory, 0, 6000, false, 2, hardware)).Arguments.Should().NotContain("-init_hw_device");
    }

    /// <summary>Verifies the not-probed plan: the first video and audio streams, each optional.</summary>
    [Fact]
    public void Build_PlanWithoutIndexes_MapsTheFirstStreamsOptionally()
    {
        // Arrange
        var decision = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac") with { VideoStreamIndex = null, AudioStreamIndex = null };

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(_input, decision, _directory, 0, 6000, false, null)).Arguments;

        // Assert
        Pair(arguments, "-map").Should().Equal("0:v:0?", "0:a:0?");
    }

    /// <summary>Verifies the refusals: a plan without streams, a relative directory, a segment length out of range.</summary>
    [Fact]
    public void Build_InvalidJob_Throws()
    {
        // Arrange
        var nothing = Plan(PlayMethod.Transcode, StreamAction.None, StreamAction.None, null, null);
        var fine = Plan(PlayMethod.Transcode, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac");

        // Act & Assert
        FluentActions.Invoking(() => HlsCommandFactory.Build(new HlsJob(_input, nothing, _directory, 0, 6000, false, 2))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => HlsCommandFactory.Build(new HlsJob(_input, fine, "relative", 0, 6000, false, 2))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => HlsCommandFactory.Build(new HlsJob(_input, fine, _directory, 0, 60_000, false, 2))).Should().Throw<ArgumentException>();
    }

    private static PlaybackDecision Plan(
        PlayMethod method,
        StreamAction video,
        StreamAction audio,
        string? videoCodec,
        string? audioCodec,
        int? maxWidth = null,
        int? maxHeight = null,
        long? maxBitrate = null,
        int? maxChannels = 6) =>
        new(method, ["test"], 0, 1, null, video, audio, videoCodec, audioCodec, false, maxWidth, maxHeight, maxBitrate, maxChannels);

    private static List<string> Pair(IReadOnlyList<string> arguments, string option)
    {
        var values = new List<string>();
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == option)
            {
                values.Add(arguments[index + 1]);
            }
        }

        return values;
    }
}
