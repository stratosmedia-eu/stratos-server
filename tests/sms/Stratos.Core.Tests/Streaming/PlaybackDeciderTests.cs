// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Profiles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Streaming;

/// <summary>
/// The playback decision (STR-02 acceptance): a table of files × built-in profiles → method and reasons. The profiles
/// are from research (SPK-01/02 not done), so this table pins the engine's behaviour for those values; when a spike
/// changes a profile, the expected rows change with it.
/// </summary>
public sealed class PlaybackDeciderTests
{
    private const string Tizen = SamsungTizenProfile.Name;
    private const string Media3 = AndroidTvMedia3Profile.Name;
    private const string Mpv = DesktopMpvProfile.Name;

    private static readonly Dictionary<string, PlaybackSource> _files = new()
    {
        ["mp4 h264 1080p aac"] = File("mp4", Video("h264", 1920, 1080, level: 41), Audio("aac", 2)),
        ["mp4 av1 1080p aac"] = File("mp4", Video("av1", 1920, 1080), Audio("aac", 2)),
        ["mkv hevc10 4K hdr10 eac3 5.1"] = File("mkv", Video("hevc", 3840, 2160, profile: "Main 10", level: 153, depth: 10, hdr: HdrFormat.Hdr10), Audio("eac3", 6)),
        ["mkv hevc10 4K dovi truehd 7.1"] = File("mkv", Video("hevc", 3840, 2160, profile: "Main 10", level: 153, depth: 10, hdr: HdrFormat.DolbyVision), Audio("truehd", 8)),
        ["mkv h264 dts 5.1"] = File("mkv", Video("h264", 1920, 1080, level: 41), Audio("dts", 6)),
        ["avi mpeg4 mp3"] = File("avi", Video("mpeg4", 720, 400), Audio("mp3", 2)),
        ["mp4 h264 level 5.2"] = File("mp4", Video("h264", 3840, 2160, level: 52), Audio("aac", 2)),
        ["mkv vc1 ac3"] = File("mkv", Video("vc1", 1920, 1080), Audio("ac3", 6)),
        ["mkv h264 flac"] = File("mkv", Video("h264", 1920, 1080, level: 41), Audio("flac", 2)),
        ["mkv h264 10bit aac"] = File("mkv", Video("h264", 1920, 1080, profile: "High 10", level: 41, depth: 10), Audio("aac", 2)),
        ["flac album track"] = File("flac", null, Audio("flac", 2)),
        ["mkv not probed"] = new PlaybackSource("mkv", [], 1_000_000_000, 5_400_000),
        ["avi not probed"] = new PlaybackSource("avi", [], 1_000_000_000, 5_400_000),
    };

    /// <summary>Gets the table: file, profile, expected method, expected reasons (in order).</summary>
    public static TheoryData<string, string, PlayMethod, string[]> Matrix => new()
    {
        { "mp4 h264 1080p aac", Tizen, PlayMethod.DirectPlay, [] },
        { "mp4 h264 1080p aac", Media3, PlayMethod.DirectPlay, [] },
        { "mp4 h264 1080p aac", Mpv, PlayMethod.DirectPlay, [] },
        { "mkv hevc10 4K hdr10 eac3 5.1", Tizen, PlayMethod.DirectPlay, [] },
        { "mp4 av1 1080p aac", Tizen, PlayMethod.Transcode, [PlaybackReasons.VideoCodecNotSupported] },
        { "mkv hevc10 4K hdr10 eac3 5.1", Media3, PlayMethod.DirectPlay, [] },
        { "mkv hevc10 4K hdr10 eac3 5.1", Mpv, PlayMethod.DirectPlay, [] },
        { "mkv hevc10 4K dovi truehd 7.1", Tizen, PlayMethod.Transcode, [PlaybackReasons.AudioCodecNotSupported, PlaybackReasons.HdrFormatNotSupported, PlaybackReasons.AudioChannelsNotSupported] },
        { "mkv hevc10 4K dovi truehd 7.1", Media3, PlayMethod.Transcode, [PlaybackReasons.AudioCodecNotSupported, PlaybackReasons.HdrFormatNotSupported, PlaybackReasons.AudioChannelsNotSupported] },
        { "mkv hevc10 4K dovi truehd 7.1", Mpv, PlayMethod.DirectPlay, [] },
        { "mkv h264 dts 5.1", Tizen, PlayMethod.DirectStream, [PlaybackReasons.AudioCodecNotSupported] },
        { "mkv h264 dts 5.1", Media3, PlayMethod.DirectStream, [PlaybackReasons.AudioCodecNotSupported] },
        { "mkv h264 dts 5.1", Mpv, PlayMethod.DirectPlay, [] },
        { "avi mpeg4 mp3", Tizen, PlayMethod.Transcode, [PlaybackReasons.ContainerNotSupported] },
        { "avi mpeg4 mp3", Media3, PlayMethod.Transcode, [PlaybackReasons.ContainerNotSupported] },
        { "avi mpeg4 mp3", Mpv, PlayMethod.DirectPlay, [] },
        { "mp4 h264 level 5.2", Tizen, PlayMethod.Transcode, [PlaybackReasons.VideoLevelNotSupported] },
        { "mp4 h264 level 5.2", Mpv, PlayMethod.DirectPlay, [] },
        { "mkv vc1 ac3", Tizen, PlayMethod.Transcode, [PlaybackReasons.VideoCodecNotSupported] },
        { "mkv vc1 ac3", Media3, PlayMethod.Transcode, [PlaybackReasons.VideoCodecNotSupported] },
        { "mkv vc1 ac3", Mpv, PlayMethod.DirectPlay, [] },
        { "mkv h264 flac", Tizen, PlayMethod.DirectStream, [PlaybackReasons.AudioCodecNotSupported] },
        { "mkv h264 flac", Media3, PlayMethod.DirectPlay, [] },
        { "mkv h264 10bit aac", Tizen, PlayMethod.Transcode, [PlaybackReasons.VideoBitDepthNotSupported] },
        { "flac album track", Tizen, PlayMethod.DirectPlay, [] },
        { "flac album track", Media3, PlayMethod.DirectPlay, [] },
        { "mkv not probed", Tizen, PlayMethod.DirectPlay, [] },
        { "avi not probed", Tizen, PlayMethod.Transcode, [PlaybackReasons.ContainerNotSupported] },
    };

    /// <summary>Verifies one row of the table.</summary>
    /// <param name="file">The file (a key of the file table).</param>
    /// <param name="profileName">The built-in profile.</param>
    /// <param name="method">The expected method.</param>
    /// <param name="reasons">The expected reasons, in order.</param>
    [Theory]
    [MemberData(nameof(Matrix))]
    public void Decide_FileOnBuiltInProfile_MatchesTheTable(string file, string profileName, PlayMethod method, string[] reasons)
    {
        // Arrange
        var request = new PlaybackInfoRequest(BuiltInDeviceProfiles.Find(profileName)!);

        // Act
        var decision = PlaybackDecider.Decide(_files[file], request);

        // Assert
        decision.Method.Should().Be(method);
        decision.Reasons.Should().Equal(reasons);
    }

    /// <summary>
    /// Verifies the plan of a direct stream: the video copied, the DTS audio re-encoded to the device's first encodable
    /// codec (AAC), no size limit for the copied video.
    /// </summary>
    [Fact]
    public void Decide_DtsOnTizen_CopiesVideoAndTranscodesAudioToAac()
    {
        // Act
        var decision = PlaybackDecider.Decide(_files["mkv h264 dts 5.1"], new PlaybackInfoRequest(SamsungTizenProfile.Profile));

        // Assert
        decision.Video.Should().Be(StreamAction.Copy);
        decision.Audio.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        decision.AudioCodec.Should().Be("aac");
        decision.MaxWidth.Should().BeNull();
        decision.MaxAudioChannels.Should().Be(6);
    }

    /// <summary>Verifies a video transcode chooses the highest ladder tier below the requested bitrate.</summary>
    [Fact]
    public void Decide_TranscodeWithFourMbpsCap_Selects720p()
    {
        // Arrange
        var source = File("mkv", Video("vc1", 1920, 1080), Audio("aac", 2));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, MaxBitrate: 4_000_000));

        // Assert
        decision.Quality.Should().Be(PlaybackQualities.P720);
        decision.TargetBitrateBps.Should().Be(4_000_000);
        (decision.MaxWidth, decision.MaxHeight).Should().Be((1280, 720));
    }

    /// <summary>
    /// Verifies a thin source never lowers the resolution: the tier comes from the source size, the profile and the cap, and the
    /// source's bitrate only lowers the target.
    /// </summary>
    /// <param name="codec">The source video codec (one the profile cannot copy, so the video is re-encoded).</param>
    /// <param name="sourceBitrate">The source video bitrate in bits per second.</param>
    /// <param name="cap">The client's bitrate cap, or <c>0</c> for none.</param>
    /// <param name="quality">The expected tier.</param>
    /// <param name="target">The expected target bitrate.</param>
    /// <param name="height">The expected output height.</param>
    [Theory]
    [InlineData("vc1", 3_000_000, 10_000_000, PlaybackQualities.P1080, 3_000_000, 1080)]
    [InlineData("vc1", 3_000_000, 0, PlaybackQualities.P1080High, 3_000_000, 1080)]
    [InlineData("vc1", 5_000_000, 0, PlaybackQualities.P1080High, 5_000_000, 1080)]
    [InlineData("mpeg4", 2_000_000, 10_000_000, PlaybackQualities.P1080, 2_000_000, 1080)]
    [InlineData("vc1", 30_000_000, 4_000_000, PlaybackQualities.P720, 4_000_000, 720)]
    [InlineData("vc1", 30_000_000, 500_000, PlaybackQualities.P360, 500_000, 360)]
    public void Decide_ThinOrCappedSource_KeepsResolutionAndLowersOnlyTheTarget(string codec, long sourceBitrate, long cap, string quality, long target, int height)
    {
        // Arrange
        var source = File("mkv", Video(codec, 1920, 1080) with { Bitrate = sourceBitrate }, Audio("aac", 2));
        var profile = SamsungTizenProfile.Profile with { DirectPlay = [] };

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(profile, MaxBitrate: cap == 0 ? null : cap));

        // Assert
        decision.Video.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        decision.Quality.Should().Be(quality);
        decision.TargetBitrateBps.Should().Be(target);
        decision.MaxHeight.Should().Be(height);
    }

    /// <summary>Verifies a 4K source for a client that cannot take HEVC tops out at 1080p-high H.264 without an error.</summary>
    [Fact]
    public void Decide_4kSourceClientWithoutHevc_Selects1080pHigh()
    {
        // Arrange
        var source = File("mkv", Video("mpeg4", 3840, 2160), Audio("aac", 2));
        var profile = SamsungTizenProfile.Profile with
        {
            DirectPlay = [],
            TranscodeVideoCodecs = ["h264"],
            MaxWidth = 3840,
            MaxHeight = 2160,
        };

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(profile), serverCanEncodeHevc: true);

        // Assert
        decision.Quality.Should().Be(PlaybackQualities.P1080High);
        decision.VideoCodec.Should().Be("h264");
        (decision.MaxWidth, decision.MaxHeight).Should().Be((1920, 1080));
    }

    /// <summary>Verifies 2160p requires HEVC support from the client and the FFmpeg build.</summary>
    [Fact]
    public void Decide_2160pTranscode_RequiresClientAndServerHevc()
    {
        // Arrange
        var source = File("mkv", Video("mpeg4", 3840, 2160), Audio("aac", 2));
        var profile = SamsungTizenProfile.Profile with
        {
            DirectPlay = [],
            TranscodeVideoCodecs = ["hevc", "h264"],
            MaxWidth = 3840,
            MaxHeight = 2160,
            CodecLimits = [new CodecLimitDto("hevc", MaxWidth: 3840, MaxHeight: 2160)],
        };
        var request = new PlaybackInfoRequest(profile, MaxBitrate: 40_000_000);

        // Act
        var supported = PlaybackDecider.Decide(source, request, serverCanEncodeHevc: true);
        var noServerEncoder = PlaybackDecider.Decide(source, request);

        // Assert
        supported.Quality.Should().Be(PlaybackQualities.P2160High);
        supported.VideoCodec.Should().Be("hevc");
        (supported.MaxWidth, supported.MaxHeight).Should().Be((3840, 2160));
        noServerEncoder.Quality.Should().Be(PlaybackQualities.P1080High);
        noServerEncoder.VideoCodec.Should().Be("h264");
    }

    /// <summary>
    /// Verifies a transcode plan: H.264 (the only codec the server encodes) within the profile's and the codec's size
    /// limits; the audio is re-encoded with the video (GAPS #95), whatever the device takes.
    /// </summary>
    [Fact]
    public void Decide_DolbyVisionOnTizen_TranscodesToH264WithinTheLimits()
    {
        // Arrange
        var source = File("mkv", Video("hevc", 3840, 2160, profile: "Main 10", level: 153, depth: 10, hdr: HdrFormat.DolbyVision), Audio("eac3", 6));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile));

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.HdrFormatNotSupported);
        decision.Video.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        (decision.MaxWidth, decision.MaxHeight).Should().Be((1920, 1080));
        decision.Quality.Should().Be(PlaybackQualities.P1080High);
        decision.TargetBitrateBps.Should().Be(20_000_000);
        decision.Audio.Should().Be(StreamAction.Transcode);
        decision.ToneMapHdr.Should().BeTrue();
    }

    /// <summary>Verifies a supported HDR source is not tone-mapped when another constraint requires a transcode.</summary>
    [Fact]
    public void Decide_Hdr10OnTizenWithBitrateCap_ToneMapsForH264Output()
    {
        // Arrange
        var hdr10 = _files["mkv hevc10 4K hdr10 eac3 5.1"];
        var source = new PlaybackSource(hdr10.Container, hdr10.Streams, 100_000_000, 60_000);

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, MaxBitrate: 1_000_000));

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Video.Should().Be(StreamAction.Transcode);
        decision.Reasons.Should().Contain(PlaybackReasons.BitrateTooHigh);
        decision.ToneMapHdr.Should().BeTrue();
    }

    /// <summary>Verifies HDR is converted when an HDR-capable device receives the current 8-bit H.264 output.</summary>
    [Fact]
    public void NeedsToneMapping_Hdr10ToH264ForHdrDevice_ReturnsTrue()
    {
        var source = _files["mkv hevc10 4K hdr10 eac3 5.1"].Streams.First(stream => stream.Kind == MediaStreamKind.Video);

        PlaybackDecider.NeedsToneMapping(source, SamsungTizenProfile.Profile.HdrFormats, "h264", 8).Should().BeTrue();
    }

    /// <summary>Verifies ten-bit HEVC keeps HDR when the device supports the source format.</summary>
    [Fact]
    public void NeedsToneMapping_Hdr10ToHevc10ForHdr10Device_ReturnsFalse()
    {
        var source = _files["mkv hevc10 4K hdr10 eac3 5.1"].Streams.First(stream => stream.Kind == MediaStreamKind.Video);

        PlaybackDecider.NeedsToneMapping(source, SamsungTizenProfile.Profile.HdrFormats, "hevc", 10).Should().BeFalse();
    }

    /// <summary>Verifies ten-bit HEVC is converted to SDR when the device lacks the source HDR format.</summary>
    [Fact]
    public void NeedsToneMapping_Hdr10ToHevc10ForSdrDevice_ReturnsTrue()
    {
        var source = _files["mkv hevc10 4K hdr10 eac3 5.1"].Streams.First(stream => stream.Kind == MediaStreamKind.Video);

        PlaybackDecider.NeedsToneMapping(source, [], "hevc", 10).Should().BeTrue();
    }

    /// <summary>
    /// Verifies the rule of GAPS #95: audio is copied only when the video is copied, so one session keeps one audio codec in
    /// every run (a copied track cannot be trimmed to a resume point).
    /// </summary>
    [Fact]
    public void Decide_VideoReencodedAudioPlayable_ReencodesAudioAndCopiesItWithCopiedVideo()
    {
        // Arrange
        var reencoded = File("mkv", Video("hevc", 3840, 2160, profile: "Main 10", level: 153, depth: 10, hdr: HdrFormat.DolbyVision), Audio("aac", 2));
        var copied = File("avi", Video("h264", 1920, 1080, level: 41), Audio("aac", 2));

        // Act
        var first = PlaybackDecider.Decide(reencoded, new PlaybackInfoRequest(SamsungTizenProfile.Profile));
        var second = PlaybackDecider.Decide(copied, new PlaybackInfoRequest(SamsungTizenProfile.Profile));

        // Assert
        first.Video.Should().Be(StreamAction.Transcode);
        first.Audio.Should().Be(StreamAction.Transcode);
        first.AudioCodec.Should().Be("aac");
        second.Video.Should().Be(StreamAction.Copy);
        second.Audio.Should().Be(StreamAction.Copy);
    }

    /// <summary>Verifies that the request's bitrate cap rules out direct play and stream copy, and is carried into the plan.</summary>
    [Fact]
    public void Decide_FileAboveTheRequestCap_TranscodesUnderTheCap()
    {
        // Arrange: 1 GB over 6 minutes is about 22 Mbit/s.
        var source = File("mp4", Video("h264", 1920, 1080, level: 41), Audio("aac", 2)) with { SizeBytes = 1_000_000_000, DurationMs = 360_000 };

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, MaxBitrate: 8_000_000));

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.BitrateTooHigh);
        decision.MaxBitrate.Should().Be(8_000_000);
        decision.Audio.Should().Be(StreamAction.Transcode);
    }

    /// <summary>
    /// Verifies that image subtitle formats the device cannot draw are burned in, while a device that draws PGS plays
    /// directly; no subtitle chosen means no burn-in.
    /// </summary>
    /// <param name="codec">The selected image subtitle codec.</param>
    [Theory]
    [InlineData("hdmv_pgs_subtitle")]
    [InlineData("dvd_subtitle")]
    [InlineData("dvb_subtitle")]
    public void Decide_ImageSubtitleChosen_BurnsInOnlyWhereTheDeviceCannotDrawIt(string codec)
    {
        // Arrange
        var source = File("mkv", Video("h264", 1920, 1080, level: 41), Audio("aac", 2), Subtitle(2, codec));

        // Act
        var tizen = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, SubtitleStreamIndex: 2));
        var media3CanDraw = codec is "hdmv_pgs_subtitle" or "dvb_subtitle";
        var media3 = PlaybackDecider.Decide(source, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, SubtitleStreamIndex: 2));
        var none = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile));

        // Assert
        tizen.Method.Should().Be(PlayMethod.Transcode);
        tizen.Reasons.Should().Equal(PlaybackReasons.SubtitleFormatNotSupported);
        tizen.BurnInSubtitles.Should().BeTrue();
        tizen.SubtitleStreamIndex.Should().Be(2);
        media3.Method.Should().Be(media3CanDraw ? PlayMethod.DirectPlay : PlayMethod.Transcode);
        media3.BurnInSubtitles.Should().Be(!media3CanDraw);
        none.Method.Should().Be(PlayMethod.DirectPlay);
        none.SubtitleStreamIndex.Should().BeNull();
    }

    /// <summary>
    /// Verifies JFC-04.3: a device that takes text subtitles as a file plays a text subtitle (embedded or in a file next to the
    /// video) directly, without burn-in, while a picture subtitle it cannot draw is still burned in.
    /// </summary>
    [Fact]
    public void Decide_DeviceTakingSubtitleFiles_NeedsNoBurnInForTextSubtitles()
    {
        // Arrange
        var source = new PlaybackSource(
            "mkv", [Video("h264", 1920, 1080, level: 41), Audio("aac", 2) with { Index = 1 }, Subtitle(2, "subrip"), Subtitle(3, "hdmv_pgs_subtitle")], null, null);
        var profile = SamsungTizenProfile.Profile with { SubtitleFormats = [], ExternalSubtitleFormats = ["vtt"] };
        var withoutFiles = SamsungTizenProfile.Profile with { SubtitleFormats = [] };

        // Act
        var text = PlaybackDecider.Decide(source, new PlaybackInfoRequest(profile, SubtitleStreamIndex: 2));
        var picture = PlaybackDecider.Decide(source, new PlaybackInfoRequest(profile, SubtitleStreamIndex: 3));
        var textWithoutFiles = PlaybackDecider.Decide(source, new PlaybackInfoRequest(withoutFiles, SubtitleStreamIndex: 2));

        // Assert
        text.Method.Should().Be(PlayMethod.DirectPlay);
        text.BurnInSubtitles.Should().BeFalse();
        text.SubtitleStreamIndex.Should().Be(2);
        picture.Method.Should().Be(PlayMethod.Transcode);
        picture.BurnInSubtitles.Should().BeTrue();
        textWithoutFiles.BurnInSubtitles.Should().BeTrue("a device that takes no subtitle format at all gets them drawn into the video");
    }

    /// <summary>Verifies the audio choice: the requested stream, else the file's default, else its first.</summary>
    [Fact]
    public void Decide_AudioStreams_PicksTheRequestedThenTheDefault()
    {
        // Arrange
        var source = new PlaybackSource("mkv", [Video("h264", 1920, 1080, level: 41), Audio("aac", 2) with { Index = 1, IsDefault = false }, Audio("ac3", 6) with { Index = 2, IsDefault = true }], null, null);

        // Act
        var chosen = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, AudioStreamIndex: 1));
        var byDefault = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile));
        var unknown = PlaybackDecider.Decide(source, new PlaybackInfoRequest(SamsungTizenProfile.Profile, AudioStreamIndex: 9));

        // Assert
        chosen.AudioStreamIndex.Should().Be(1);
        byDefault.AudioStreamIndex.Should().Be(2);
        unknown.AudioStreamIndex.Should().Be(2);
    }

    /// <summary>Verifies the not-probed fallback: both streams are re-encoded from the file's first streams.</summary>
    [Fact]
    public void Decide_NotProbedAndContainerUnsupported_TranscodesBoth()
    {
        // Act
        var decision = PlaybackDecider.Decide(_files["avi not probed"], new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile));

        // Assert
        (decision.Video, decision.Audio).Should().Be((StreamAction.Transcode, StreamAction.Transcode));
        (decision.VideoStreamIndex, decision.AudioStreamIndex).Should().Be((null, null));
        (decision.VideoCodec, decision.AudioCodec).Should().Be(("h264", "aac"));
    }

    /// <summary>Verifies the container aliases.</summary>
    /// <param name="extension">The file extension.</param>
    /// <param name="expected">The profile's container name.</param>
    [Theory]
    [InlineData("M4V", "mp4")]
    [InlineData(".m2ts", "ts")]
    [InlineData("mpg", "mpeg")]
    [InlineData("mkv", "mkv")]
    public void Normalize_Extension_GivesTheContainerName(string extension, string expected)
    {
        // Act & Assert
        ContainerNames.Normalize(extension).Should().Be(expected);
    }

    /// <summary>Verifies that every built-in profile can be found by its name, in any case.</summary>
    [Fact]
    public void Find_EveryBuiltInName_FindsIt()
    {
        // Act & Assert
        BuiltInDeviceProfiles.All.Select(profile => profile.Name).Should().Equal(Tizen, Media3, Mpv);
        BuiltInDeviceProfiles.Find("SAMSUNG-TIZEN").Should().BeSameAs(SamsungTizenProfile.Profile);
        BuiltInDeviceProfiles.Find("roku").Should().BeNull();
    }

    private static PlaybackSource File(string container, MediaStreamDto? video, MediaStreamDto audio, MediaStreamDto? subtitle = null) =>
        new(container, [.. new[] { video, audio with { Index = 1 }, subtitle }.OfType<MediaStreamDto>()], null, null);

    private static MediaStreamDto Video(string codec, int width, int height, string? profile = null, int? level = null, int depth = 8, HdrFormat hdr = HdrFormat.Sdr) =>
        new() { Index = 0, Kind = MediaStreamKind.Video, Codec = codec, Width = width, Height = height, Profile = profile, Level = level, BitDepth = depth, Hdr = hdr, FrameRate = 23.976 };

    private static MediaStreamDto Audio(string codec, int channels) =>
        new() { Index = 1, Kind = MediaStreamKind.Audio, Codec = codec, Channels = channels, IsDefault = true };

    private static MediaStreamDto Subtitle(int index, string codec) =>
        new() { Index = index, Kind = MediaStreamKind.Subtitle, Codec = codec };
}
