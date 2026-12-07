// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Profiles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Streaming;

/// <summary>
/// The device's own report narrows the static profile (GAPS #71): the Android TV profile assumes 4K HDR10, the 2015
/// Bravia decodes at most 1920×1088 with no HDR (SPK-01).
/// </summary>
public sealed class DeviceCapabilityLimitsTests
{
    private static readonly PlaybackSource _hevc4KHdr = File(
        "mkv", Video("hevc", 3840, 2160, profile: "Main 10", level: 153, depth: 10, hdr: HdrFormat.Hdr10), Audio("eac3", 6));

    private static readonly PlaybackSource _h2641080 = File("mp4", Video("h264", 1920, 1080, level: 41), Audio("aac", 2));

    /// <summary>What SPK-01 measured on the Bravia: AVC, HEVC (Main, Main 10) and MPEG-2 in hardware up to 1920×1088, no HDR, PCM output.</summary>
    private static DeviceCapabilitiesDto Bravia => new()
    {
        VideoCodecs =
        [
            new CodecLimitDto("h264", MaxWidth: 1920, MaxHeight: 1088, MaxBitDepth: 8, MaxLevel: 42, MaxFrameRate: 60),
            new CodecLimitDto("hevc", MaxWidth: 1920, MaxHeight: 1088, MaxBitDepth: 10, MaxLevel: 153, MaxFrameRate: 60, Profiles: ["Main", "Main 10"]),
            new CodecLimitDto("mpeg2video", MaxWidth: 1920, MaxHeight: 1088),
        ],
        AudioCodecs = [new("aac", 8), new("mp3", 2), new("ac3", 6), new("eac3", 8), new("flac", 8), new("opus", 8), new("vorbis", 8)],
        HdrFormats = [],
    };

    /// <summary>A 4K HDR10 Google TV device that reports what the static profile assumes.</summary>
    private static DeviceCapabilitiesDto Capable4K => new()
    {
        VideoCodecs =
        [
            new CodecLimitDto("h264", MaxWidth: 4096, MaxHeight: 2176, MaxBitDepth: 8, MaxLevel: 52, MaxFrameRate: 60),
            new CodecLimitDto("hevc", MaxWidth: 4096, MaxHeight: 2176, MaxBitDepth: 10, MaxLevel: 156, MaxFrameRate: 60, Profiles: ["Main", "Main 10"]),
            new CodecLimitDto("vp9", MaxWidth: 4096, MaxHeight: 2176, MaxBitDepth: 10, MaxFrameRate: 60),
        ],
        AudioCodecs = [new("aac", 8), new("eac3", 8, Passthrough: true), new("ac3", 6, Passthrough: true)],
        HdrFormats = [HdrFormat.Hdr10, HdrFormat.Hlg, HdrFormat.DolbyVision],
        Passthrough = true,
    };

    /// <summary>
    /// Verifies that 4K HEVC HDR10 on a device that reports 1080p decoders and no HDR is transcoded to H.264 within 1920×1088 (the decoder's macroblock-aligned height),
    /// where the static profile alone would have played it directly.
    /// </summary>
    [Fact]
    public void Decide_4KHevcOnA1080pOnlyDevice_TranscodesWithinTheDeviceLimits()
    {
        // Arrange
        var request = new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Bravia);

        // Act
        var withoutReport = PlaybackDecider.Decide(_hevc4KHdr, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile));
        var decision = PlaybackDecider.Decide(_hevc4KHdr, request);

        // Assert
        withoutReport.Method.Should().Be(PlayMethod.DirectPlay);
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.VideoResolutionNotSupported, PlaybackReasons.HdrFormatNotSupported);
        decision.Video.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        // The device allows 1920×1088; the ladder's 1080p tier (TRN-04) keeps the output at 1920×1080.
        (decision.MaxWidth, decision.MaxHeight).Should().Be((1920, 1080));
        decision.Audio.Should().Be(StreamAction.Transcode);
    }

    /// <summary>Verifies that the same file plays directly on a device that reports 4K HDR10 decoding.</summary>
    [Fact]
    public void Decide_4KHevcOnACapableDevice_PlaysDirectly()
    {
        // Arrange
        var request = new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Capable4K);

        // Act
        var decision = PlaybackDecider.Decide(_hevc4KHdr, request);

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectPlay);
        decision.Reasons.Should().BeEmpty();
    }

    /// <summary>Verifies that 1080p H.264 still plays directly on the 1080p device.</summary>
    [Fact]
    public void Decide_1080pH264On1080pDevice_PlaysDirectly()
    {
        // Arrange
        var request = new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Bravia);

        // Act
        var decision = PlaybackDecider.Decide(_h2641080, request);

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectPlay);
    }

    /// <summary>Verifies that a codec the profile names but the device does not report is not played or copied.</summary>
    [Fact]
    public void Decide_CodecTheDeviceDoesNotReport_TranscodesTheVideo()
    {
        // Arrange: VP9 only in software on the Bravia, so not reported.
        var vp9 = File("mkv", Video("vp9", 1920, 1080), Audio("opus", 2));
        var request = new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Bravia);

        // Act
        var decision = PlaybackDecider.Decide(vp9, request);

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.VideoCodecNotSupported);
        decision.VideoCodec.Should().Be("h264");
    }

    /// <summary>
    /// Verifies that passthrough entries count only while passthrough is on: E-AC-3 5.1 plays directly with it, and the
    /// audio is re-encoded without it on a device that has no E-AC-3 decoder.
    /// </summary>
    [Fact]
    public void Decide_PassthroughOnlyAudio_CountsOnlyWhilePassthroughIsOn()
    {
        // Arrange
        var file = File("mkv", Video("hevc", 1920, 1080, profile: "Main", level: 120), Audio("eac3", 6));

        // Act
        var on = PlaybackDecider.Decide(file, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Capable4K));
        var off = PlaybackDecider.Decide(file, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: Capable4K with { Passthrough = false }));

        // Assert
        on.Method.Should().Be(PlayMethod.DirectPlay);
        off.Method.Should().Be(PlayMethod.DirectStream);
        off.Reasons.Should().Equal(PlaybackReasons.AudioCodecNotSupported);
        off.AudioCodec.Should().Be("aac");
    }

    /// <summary>Verifies that a codec's own channel limit rules out a stream with more channels.</summary>
    [Fact]
    public void Decide_MoreChannelsThanTheCodecReports_ReencodesTheAudio()
    {
        // Arrange: the profile allows 6 channels, the device's AC-3 path only 2.
        var file = File("mkv", Video("h264", 1920, 1080, level: 41), Audio("ac3", 6));
        var capabilities = Bravia with { AudioCodecs = [new("aac", 8), new("ac3", 2)] };

        // Act
        var decision = PlaybackDecider.Decide(file, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, DeviceCapabilities: capabilities));

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectStream);
        decision.Reasons.Should().Equal(PlaybackReasons.AudioChannelsNotSupported);
        decision.AudioCodec.Should().Be("aac");
        decision.MaxAudioChannels.Should().Be(6);
    }

    /// <summary>Verifies that the report never widens the profile: larger limits and extra codecs or HDR formats are ignored.</summary>
    [Fact]
    public void Apply_ReportWiderThanTheProfile_KeepsTheProfileLimits()
    {
        // Arrange
        var capabilities = new DeviceCapabilitiesDto
        {
            VideoCodecs = [new CodecLimitDto("h264", MaxWidth: 8192, MaxHeight: 4320, MaxLevel: 62), new CodecLimitDto("av1", MaxWidth: 8192)],
            HdrFormats = [HdrFormat.Hdr10, HdrFormat.DolbyVision],
        };

        // Act
        var profile = DeviceCapabilityLimits.Apply(AndroidTvMedia3Profile.Profile, capabilities);

        // Assert
        profile.CodecLimits.Should().ContainSingle()
            .Which.Should().Be(new CodecLimitDto("h264", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 8, MaxLevel: 51, MaxFrameRate: 60));
        profile.TranscodeVideoCodecs.Should().Equal("h264");
        profile.DirectPlay.SelectMany(each => each.VideoCodecs).Distinct().Should().Equal("h264");
        profile.DirectPlay.Should().Contain(each => each.VideoCodecs.Count == 0, "the entry for audio-only files stays");
        profile.HdrFormats.Should().Equal(HdrFormat.Hdr10);
    }

    /// <summary>Verifies that an empty report (nothing measured) leaves the profile as it is.</summary>
    [Fact]
    public void Apply_EmptyReport_LeavesTheProfile()
    {
        // Act
        var profile = DeviceCapabilityLimits.Apply(AndroidTvMedia3Profile.Profile, new DeviceCapabilitiesDto());

        // Assert
        profile.Should().BeEquivalentTo(AndroidTvMedia3Profile.Profile);
    }

    private static PlaybackSource File(string container, MediaStreamDto video, MediaStreamDto audio) =>
        new(container, [video, audio], null, null);

    private static MediaStreamDto Video(string codec, int width, int height, string? profile = null, int? level = null, int depth = 8, HdrFormat hdr = HdrFormat.Sdr) =>
        new() { Index = 0, Kind = MediaStreamKind.Video, Codec = codec, Width = width, Height = height, Profile = profile, Level = level, BitDepth = depth, Hdr = hdr, FrameRate = 23.976 };

    private static MediaStreamDto Audio(string codec, int channels) =>
        new() { Index = 1, Kind = MediaStreamKind.Audio, Codec = codec, Channels = channels, IsDefault = true };
}
