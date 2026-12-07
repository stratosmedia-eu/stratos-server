// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Profiles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Streaming;

/// <summary>
/// Verifies the server's samsung-tizen device profile and playback decisions based on the SPK-02 measured matrix (TVW-04a).
/// </summary>
public sealed class SamsungTizenProfileTests
{
    private static readonly DeviceProfileDto Profile = SamsungTizenProfile.Profile;

    /// <summary>
    /// Verifies that the profile is registered in <see cref="BuiltInDeviceProfiles"/> and configured with the platform ceiling (4K; a device narrows it).
    /// </summary>
    [Fact]
    public void Profile_BuiltIn_IsRegisteredWithThePlatformCeiling()
    {
        // Act
        var registered = BuiltInDeviceProfiles.Find(SamsungTizenProfile.Name);

        // Assert
        registered.Should().NotBeNull();
        registered!.Name.Should().Be("samsung-tizen");
        registered.MaxWidth.Should().Be(3840);
        registered.MaxHeight.Should().Be(2160);
        registered.SubtitleFormats.Should().Equal("subrip", "webvtt");
        registered.TranscodeVideoCodecs.Should().Equal("h264", "hevc");
        registered.TranscodeAudioCodecs.Should().Equal("aac", "ac3", "eac3", "mp3");
    }

    /// <summary>
    /// Verifies that DTS audio transcodes to AAC while video is copied (direct stream), as measured in SPK-02.
    /// </summary>
    [Fact]
    public void Decide_DtsAudio_TranscodesAudioToAacAndCopiesVideo()
    {
        // Arrange
        var source = File(
            "mkv",
            Video("h264", 1920, 1080, level: 41),
            Audio("dts", 6));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(Profile));

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectStream);
        decision.Reasons.Should().Equal(PlaybackReasons.AudioCodecNotSupported);
        decision.Video.Should().Be(StreamAction.Copy);
        decision.Audio.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        decision.AudioCodec.Should().Be("aac");
        decision.MaxAudioChannels.Should().Be(6);
    }

    /// <summary>
    /// Verifies that AV1 video transcodes to H.264 because AVPlay cannot direct-play AV1 (SPK-02).
    /// </summary>
    [Fact]
    public void Decide_Av1Video_TranscodesVideoToH264()
    {
        // Arrange
        var source = File(
            "mp4",
            Video("av1", 1920, 1080),
            Audio("aac", 2));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(Profile));

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.VideoCodecNotSupported);
        decision.Video.Should().Be(StreamAction.Transcode);
        decision.VideoCodec.Should().Be("h264");
        decision.Audio.Should().Be(StreamAction.Transcode);
        decision.AudioCodec.Should().Be("aac");
    }

    /// <summary>
    /// Verifies that a 1080p HEVC 10-bit MKV with HDR10 and E-AC-3 5.1 direct-plays on Tizen (SPK-02).
    /// </summary>
    [Fact]
    public void Decide_Hevc10BitMkv1080p_DirectPlays()
    {
        // Arrange
        var source = File(
            "mkv",
            Video("hevc", 1920, 1080, profile: "Main 10", level: 120, depth: 10, hdr: HdrFormat.Hdr10),
            Audio("eac3", 6));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(Profile));

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectPlay);
        decision.Reasons.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that H.264 1080p MP4 with AAC audio direct-plays.
    /// </summary>
    [Fact]
    public void Decide_H264Mp41080p_DirectPlays()
    {
        // Arrange
        var source = File(
            "mp4",
            Video("h264", 1920, 1080, level: 41),
            Audio("aac", 2));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(Profile));

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectPlay);
        decision.Reasons.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that unsupported image subtitles (PGS) trigger transcode with burn-in.
    /// </summary>
    [Fact]
    public void Decide_ImageSubtitle_BurnsInSubtitles()
    {
        // Arrange
        var source = File(
            "mkv",
            Video("h264", 1920, 1080, level: 41),
            Audio("aac", 2),
            Subtitle(2, "hdmv_pgs_subtitle"));

        // Act
        var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(Profile, SubtitleStreamIndex: 2));

        // Assert
        decision.Method.Should().Be(PlayMethod.Transcode);
        decision.Reasons.Should().Equal(PlaybackReasons.SubtitleFormatNotSupported);
        decision.BurnInSubtitles.Should().BeTrue();
        decision.SubtitleStreamIndex.Should().Be(2);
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
