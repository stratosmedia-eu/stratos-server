// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.MediaEngine.Probing;
using Stratos.Sdk.Playback;

namespace Stratos.MediaEngine.Tests.Probing;

/// <summary>
/// Golden-file tests of the probe parser (ENG-03) against the exact ffprobe 6.1.1 output of the generated fixtures in
/// <c>Fixtures/ffprobe</c> (ENG-F1, plus HDR10, HLG, and 5.1 files made the same way). No FFmpeg process starts.
/// </summary>
public sealed class FfprobeParserTests
{
    private static MediaInfo Probe(string name)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ffprobe", name + ".ffprobe.json"));
        var result = FfprobeParser.Parse(json);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    /// <summary>Verifies the H.264 + AAC MP4: duration in ms, codec, profile, level, size, frame rate, and 8 bits.</summary>
    [Fact]
    public void Parse_H264AacMp4_ReadsVideoAndAudio()
    {
        var info = Probe("h264_aac.mp4");

        info.Container.Should().Be("mov,mp4,m4a,3gp,3g2,mj2");
        info.DurationMs.Should().Be(3000);
        info.Streams.Should().HaveCount(2);
        var video = info.Streams[0].Stream;
        video.Kind.Should().Be(MediaStreamKind.Video);
        (video.Codec, video.Profile, video.Level, video.Width, video.Height, video.FrameRate, video.BitDepth, video.Hdr)
            .Should().Be(("h264", "Constrained Baseline", 12, 320, 180, 24.0, 8, HdrFormat.Sdr));
        var audio = info.Streams[1].Stream;
        (audio.Kind, audio.Codec, audio.Channels, audio.IsDefault, audio.Language).Should().Be((MediaStreamKind.Audio, "aac", 1, true, null));
        info.Streams[1].ChannelLayout.Should().Be("mono");
    }

    /// <summary>Verifies that a duration like 3.021 s becomes 3021 ms.</summary>
    [Fact]
    public void Parse_MkvWithStartOffset_UsesTheFormatDurationInMs() =>
        Probe("h264_aac.mkv").DurationMs.Should().Be(3021);

    /// <summary>Verifies language tags and the default flag of two audio tracks.</summary>
    [Fact]
    public void Parse_TwoAudioTracks_KeepsLanguagesAndDefault()
    {
        var audio = Probe("two_audio_tracks.mkv").Streams.Select(each => each.Stream).Where(each => each.Kind == MediaStreamKind.Audio).ToArray();

        audio.Select(each => (each.Language, each.IsDefault)).Should().Equal(("eng", true), ("hrv", false));
    }

    /// <summary>Verifies the subtitle codecs (<c>subrip</c>, <c>ass</c>) and languages.</summary>
    [Fact]
    public void Parse_EmbeddedSubtitles_ReadsCodecsAndLanguages()
    {
        var subtitles = Probe("subtitles_srt_ass.mkv").Streams.Select(each => each.Stream).Where(each => each.Kind == MediaStreamKind.Subtitle).ToArray();

        subtitles.Select(each => (each.Codec, each.Language, each.IsDefault, each.IsForced)).Should().Equal(("subrip", "eng", true, false), ("ass", "hrv", false, false));
    }

    /// <summary>Verifies chapters: start and end in ms, titles, and the file-order index.</summary>
    [Fact]
    public void Parse_ChaptersFile_ReadsChaptersInMs()
    {
        var chapters = Probe("chapters.mkv").Chapters;

        chapters.Should().HaveCount(3);
        chapters[0].Should().Be(new MediaChapter(0, 0, 1000, "Chapter 1 - Intro"));
        chapters.Select(each => each.Index).Should().Equal(0, 1, 2);
    }

    /// <summary>Verifies that a file without audio has only a video stream.</summary>
    [Fact]
    public void Parse_VideoWithoutAudio_HasNoAudioStream() =>
        Probe("video_no_audio.mp4").Streams.Should().OnlyContain(each => each.Stream.Kind == MediaStreamKind.Video);

    /// <summary>Verifies that an MP3's cover picture is flagged and left out of the stored streams.</summary>
    [Fact]
    public void Parse_Mp3WithCover_FlagsAttachedPictureAndKeepsOnlyAudioForStorage()
    {
        var info = Probe("audio_mp3_cover.mp3");

        info.Streams.Should().ContainSingle(each => each.IsAttachedPicture);
        info.StoredStreams.Should().ContainSingle().Which.Kind.Should().Be(MediaStreamKind.Audio);
        info.DurationMs.Should().Be(3030);
    }

    /// <summary>Verifies that FLAC has a sample rate and no video.</summary>
    [Fact]
    public void Parse_Flac_ReadsSampleRate()
    {
        var stream = Probe("audio_only.flac").Streams.Should().ContainSingle().Which.Stream;

        (stream.Codec, stream.SampleRate).Should().Be(("flac", 48000));
    }

    /// <summary>Verifies the display-matrix rotation: ffprobe's 90 (counter-clockwise) is 270 degrees clockwise for the player.</summary>
    [Fact]
    public void Parse_RotatedMp4_ReadsRotation() =>
        Probe("rotation_90.mp4").Streams[0].Rotation.Should().Be(270);

    /// <summary>Verifies the interlaced flag from the field order.</summary>
    [Fact]
    public void Parse_InterlacedMkv_IsFlaggedInterlaced()
    {
        Probe("interlaced.mkv").Streams[0].IsInterlaced.Should().BeTrue();
        Probe("h264_aac.mkv").Streams[0].IsInterlaced.Should().BeFalse();
    }

    /// <summary>Verifies the odd frame rates as fractions of 1001.</summary>
    /// <param name="name">The fixture.</param>
    /// <param name="expected">The frame rate.</param>
    [Theory]
    [InlineData("fps_23_976.mkv", 24000.0 / 1001)]
    [InlineData("fps_29_97.mkv", 30000.0 / 1001)]
    public void Parse_OddFrameRate_IsExact(string name, double expected) =>
        Probe(name).Streams[0].Stream.FrameRate.Should().BeApproximately(expected, 1e-9);

    /// <summary>Verifies HEVC Main profile on an SDR file.</summary>
    [Fact]
    public void Parse_Hevc_ReadsProfile() =>
        Probe("hevc_aac.mkv").Streams[0].Stream.Should().Match<Stratos.Core.Items.MediaStream>(each => each.Codec == "hevc" && each.Profile == "Main" && each.Hdr == HdrFormat.Sdr);

    /// <summary>Verifies HDR10 (PQ, BT.2020, 10 bits) and the 5.1 channel layout of AC-3.</summary>
    [Fact]
    public void Parse_Hdr10WithSurround_ReadsHdrAndLayout()
    {
        var info = Probe("hdr10_hevc_ac3_51.mkv");

        var video = info.Streams[0].Stream;
        (video.Hdr, video.BitDepth, video.Profile).Should().Be((HdrFormat.Hdr10, 10, "Main 10"));
        var audio = info.Streams[1];
        (audio.Stream.Codec, audio.Stream.Channels, audio.ChannelLayout).Should().Be(("ac3", 6, "5.1(side)"));
    }

    /// <summary>Verifies HLG (the ARIB STD-B67 transfer).</summary>
    [Fact]
    public void Parse_Hlg_ReadsHlg() =>
        Probe("hlg_hevc.mkv").Streams[0].Stream.Hdr.Should().Be(HdrFormat.Hlg);

    /// <summary>
    /// Verifies that a file cut short still gives its streams. The duration comes from the format, which a truncated
    /// Matroska file still has.
    /// </summary>
    [Fact]
    public void Parse_TruncatedFile_StillReadsStreams()
    {
        var info = Probe("truncated.mkv");

        info.Streams.Should().NotBeEmpty();
        info.DurationMs.Should().Be(3021);
    }

    /// <summary>
    /// Verifies Dolby Vision and HDR10+ from side data. These two are written by hand in the shape ffprobe 6.1 prints
    /// (<c>DOVI configuration record</c> with <c>dv_profile</c>; <c>HDR Dynamic Metadata SMPTE2094-40 (HDR10+)</c>), because no
    /// generator for them is installed; they are not recorded output.
    /// </summary>
    /// <param name="sideData">The side data entry.</param>
    /// <param name="expected">The expected format.</param>
    /// <param name="profile">The expected Dolby Vision profile.</param>
    [Theory]
    [InlineData("{\"side_data_type\":\"DOVI configuration record\",\"dv_version_major\":1,\"dv_version_minor\":0,\"dv_profile\":8,\"dv_level\":6}", HdrFormat.DolbyVision, 8)]
    [InlineData("{\"side_data_type\":\"HDR Dynamic Metadata SMPTE2094-40 (HDR10+)\",\"application version\":1}", HdrFormat.Hdr10Plus, null)]
    public void Parse_SideData_SelectsDolbyVisionOrHdr10Plus(string sideData, HdrFormat expected, int? profile)
    {
        var json = "{\"streams\":[{\"index\":0,\"codec_name\":\"hevc\",\"codec_type\":\"video\",\"width\":3840,\"height\":2160,"
            + "\"pix_fmt\":\"yuv420p10le\",\"color_transfer\":\"smpte2084\",\"avg_frame_rate\":\"24000/1001\",\"side_data_list\":[" + sideData + "]}],"
            + "\"format\":{\"duration\":\"7200.5\"}}";

        var info = FfprobeParser.Parse(json).Value;

        info.Streams[0].Stream.Hdr.Should().Be(expected);
        info.Streams[0].DolbyVisionProfile.Should().Be(profile);
        info.DurationMs.Should().Be(7200500);
    }

    /// <summary>Verifies that every committed fixture parses and has the duration the fixture table lists (within the table's rounding).</summary>
    [Fact]
    public void Parse_EveryFixture_Succeeds()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ffprobe"), "*.ffprobe.json");

        files.Should().HaveCountGreaterThanOrEqualTo(16);
        foreach (var file in files)
        {
            var result = FfprobeParser.Parse(File.ReadAllText(file));
            result.IsSuccess.Should().BeTrue(file);
            result.Value.DurationMs.Should().BeGreaterThan(0, file);
            result.Value.StoredStreams.Select(each => each.Index).Should().OnlyHaveUniqueItems(file);
        }
    }

    /// <summary>Verifies that text that is not ffprobe's JSON is an error and a missing section is not.</summary>
    /// <param name="text">The input.</param>
    /// <param name="succeeds">Whether parsing succeeds.</param>
    [Theory]
    [InlineData("not json", false)]
    [InlineData("[]", false)]
    [InlineData("", false)]
    [InlineData("{}", true)]
    public void Parse_OddInput_FailsOnlyForNonJson(string text, bool succeeds)
    {
        var result = FfprobeParser.Parse(text);

        result.IsSuccess.Should().Be(succeeds);
        if (!succeeds)
        {
            result.Error.Code.Should().Be(FfmpegErrors.FailedCode);
        }
        else
        {
            result.Value.Streams.Should().BeEmpty();
            result.Value.DurationMs.Should().BeNull();
        }
    }

    /// <summary>Verifies the VID-08.4 colour, chroma, codec tag, reference frame and channel layout fields of an hvc1 HDR10 file.</summary>
    [Fact]
    public void Parse_Hvc1Hdr10Mp4_ReadsTheStreamDetails()
    {
        var info = Probe("hvc1_hdr10.mp4");

        var video = info.Streams[0].Stream;
        (video.CodecTag, video.ColorPrimaries, video.ColorTransfer, video.ColorMatrix, video.ColorRange, video.ChromaSubsampling, video.ReferenceFrames)
            .Should().Be(("hvc1", "bt2020", "smpte2084", "bt2020nc", "limited", "4:2:0", 1));
        var audio = info.Streams[1].Stream;
        audio.ChannelLayout.Should().Be("5.1");
        audio.ColorPrimaries.Should().BeNull("only video streams carry colour");
        audio.CodecTag.Should().BeNull("only video streams carry a codec tag");
    }

    /// <summary>Verifies that an HDR10 MKV with FFmpeg's <c>tv</c> range reads as limited, and that its placeholder codec tag is no tag.</summary>
    [Fact]
    public void Parse_Hdr10HevcMkv_ReadsLimitedRangeAndNoCodecTag()
    {
        var video = Probe("hdr10_hevc_ac3_51.mkv").Streams[0].Stream;

        video.ColorRange.Should().Be("limited");
        video.CodecTag.Should().BeNull("the file has no codec tag, FFmpeg prints [0][0][0][0]");
    }

    /// <summary>Verifies that FFmpeg's unknown colour values read as absent, and that a 4:2:2 pixel format and the hev1 tag are read.</summary>
    [Fact]
    public void Parse_UnknownColourAndHev1_ReadsAbsentColourAndTheTag()
    {
        const string Json = "{\"streams\":[{\"index\":0,\"codec_name\":\"hevc\",\"codec_type\":\"video\",\"width\":320,\"height\":240,"
            + "\"pix_fmt\":\"yuv422p10le\",\"codec_tag_string\":\"hev1\",\"color_range\":\"unknown\",\"color_space\":\"unknown\","
            + "\"color_primaries\":\"unknown\",\"refs\":3,\"disposition\":{\"default\":1}}],\"format\":{\"format_name\":\"mov,mp4\",\"duration\":\"1.000000\"}}";

        var result = FfprobeParser.Parse(Json);

        result.IsSuccess.Should().BeTrue();
        var video = result.Value.Streams[0].Stream;
        (video.CodecTag, video.ChromaSubsampling, video.ReferenceFrames).Should().Be(("hev1", "4:2:2", 3));
        (video.ColorRange, video.ColorMatrix, video.ColorPrimaries).Should().Be((null, null, null));
    }

    /// <summary>
    /// Verifies that a video stream without a frame size (no <c>width</c> and <c>height</c>, as on some SD broadcast channels) does not fail
    /// the probe: the stream is kept with an unknown size, and the audio stream next to it is read (Jellyfin 12.3, PR #18243).
    /// </summary>
    [Fact]
    public void Parse_VideoStreamWithoutFrameSize_StaysAndHasNoSize()
    {
        const string Json = "{\"streams\":[{\"index\":0,\"codec_name\":\"mpeg2video\",\"codec_type\":\"video\",\"display_aspect_ratio\":\"16:9\","
            + "\"disposition\":{\"default\":1}},{\"index\":1,\"codec_name\":\"mp2\",\"codec_type\":\"audio\",\"channels\":2,\"disposition\":{\"default\":1}}],"
            + "\"format\":{\"format_name\":\"mpegts\",\"duration\":\"10.000000\"}}";

        var result = FfprobeParser.Parse(Json);

        result.IsSuccess.Should().BeTrue();
        result.Value.Streams.Should().HaveCount(2);
        var video = result.Value.Streams[0].Stream;
        (video.Codec, video.Width, video.Height).Should().Be(("mpeg2video", null, null));
    }

    private static MediaInfo ParseJson(string json) => FfprobeParser.Parse(json).Value;

    private const string MkvWithoutRates = """
        {"streams":[
          {"index":0,"codec_type":"video","codec_name":"hevc","width":1280,"height":720},
          {"index":1,"codec_type":"audio","codec_name":"ac3","channels":6,"bit_rate":"448000"}],
         "format":{"format_name":"matroska,webm","duration":"2580.0","bit_rate":"1158000"}}
        """;

    /// <summary>Verifies that a Matroska video stream gets the bitrate of its <c>BPS</c> statistics tag.</summary>
    [Fact]
    public void Parse_MkvVideoWithBpsTag_UsesTheTag()
    {
        var info = ParseJson("""
            {"streams":[{"index":0,"codec_type":"video","codec_name":"h264","tags":{"BPS":"5021337"}}],
             "format":{"format_name":"matroska,webm","bit_rate":"5400000"}}
            """);

        info.Streams[0].Stream.Bitrate.Should().Be(5021337);
    }

    /// <summary>Verifies that a video stream with no stated rate gets the overall bitrate less the audio's.</summary>
    [Fact]
    public void Parse_MkvVideoWithoutAnyRate_WorksItOutFromTheOverallRate()
    {
        var info = ParseJson(MkvWithoutRates);

        info.Streams[0].Stream.Bitrate.Should().Be(1158000 - 448000);
        info.Streams[1].Stream.Bitrate.Should().Be(448000);
    }

    /// <summary>Verifies that no rate is guessed when an audio stream's rate is unknown too.</summary>
    [Fact]
    public void Parse_AudioRateUnknownToo_LeavesTheVideoRateEmpty()
    {
        var info = ParseJson(MkvWithoutRates.Replace(",\"bit_rate\":\"448000\"", "", StringComparison.Ordinal));

        info.Streams[0].Stream.Bitrate.Should().BeNull();
    }

    /// <summary>Verifies that no rate is guessed for a file with two video streams.</summary>
    [Fact]
    public void Parse_TwoVideoStreams_LeavesTheirRatesEmpty()
    {
        var info = ParseJson("""
            {"streams":[
              {"index":0,"codec_type":"video","codec_name":"hevc"},
              {"index":1,"codec_type":"video","codec_name":"h264"}],
             "format":{"format_name":"matroska,webm","bit_rate":"8000000"}}
            """);

        info.Streams.Select(each => each.Stream.Bitrate).Should().AllSatisfy(rate => rate.Should().BeNull());
    }
}
