// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Core.Streaming.Decisions;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Plugin.JellyfinCompat.Playback;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests the mapping of a Jellyfin app's DeviceProfile onto Stratos' playback decision (JFC-04b).</summary>
public sealed class CompatDeviceProfilesTests
{
    // Shaped like jellyfin-web's profile on a Samsung TV (browserDeviceProfile.js): MP4/MKV direct play, HLS for transcodes,
    // H.264 level and profile limits, HEVC 10 bit, SDR/HDR10/HLG ranges, SRT and ASS drawn by the app, PGS burned in.
    private const string TizenLike = """
        {
          "MaxStreamingBitrate": 120000000, "StartTimeTicks": 300000000, "AudioStreamIndex": 2, "SubtitleStreamIndex": -1,
          "DeviceProfile": {
            "Name": "Jellyfin for Tizen", "MaxStreamingBitrate": 100000000,
            "DirectPlayProfiles": [
              { "Container": "mp4,m4v", "Type": "Video", "VideoCodec": "h264,hevc", "AudioCodec": "aac,ac3,eac3" },
              { "Container": "mkv", "Type": "Video", "VideoCodec": "h264,h265", "AudioCodec": "" },
              { "Container": "flac", "Type": "Audio" }
            ],
            "TranscodingProfiles": [
              { "Container": "ts", "Type": "Audio", "AudioCodec": "aac", "Protocol": "hls" },
              { "Container": "ts", "Type": "Video", "VideoCodec": "h264,hevc", "AudioCodec": "aac,ac3", "Protocol": "hls", "MaxAudioChannels": "6" }
            ],
            "CodecProfiles": [
              { "Type": "Video", "Codec": "h264", "Conditions": [
                { "Condition": "LessThanEqual", "Property": "VideoLevel", "Value": "51" },
                { "Condition": "EqualsAny", "Property": "VideoProfile", "Value": "high|main|baseline|constrained baseline" },
                { "Condition": "LessThanEqual", "Property": "VideoBitDepth", "Value": "8" } ] },
              { "Type": "Video", "Codec": "hevc", "Conditions": [ { "Condition": "LessThanEqual", "Property": "VideoBitDepth", "Value": "10" } ] },
              { "Type": "Video", "Conditions": [
                { "Condition": "LessThanEqual", "Property": "Width", "Value": "3840" },
                { "Condition": "LessThanEqual", "Property": "Height", "Value": "2160" },
                { "Condition": "EqualsAny", "Property": "VideoRangeType", "Value": "SDR|HDR10|HLG|DOVIWithHDR10" } ] },
              { "Type": "VideoAudio", "Conditions": [ { "Condition": "LessThanEqual", "Property": "AudioChannels", "Value": "8" } ] }
            ],
            "SubtitleProfiles": [
              { "Format": "srt", "Method": "Embed" }, { "Format": "ass", "Method": "Embed" }, { "Format": "vtt", "Method": "External" },
              { "Format": "pgssub", "Method": "Encode" }
            ]
          }
        }
        """;

    /// <summary>Verifies the mapped profile: containers, codecs (empty = any), transcode codecs, limits, HDR, subtitles, caps.</summary>
    [Fact]
    public void ToRequest_TizenLikeProfile_MapsEveryPart()
    {
        // Arrange
        var body = JsonSerializer.Deserialize<PlaybackInfoDto>(TizenLike, CompatJson.Options)!;

        // Act
        var request = CompatDeviceProfiles.ToRequest(body, null, null, null, null);
        var profile = request.DeviceProfile;

        // Assert
        profile.Name.Should().Be("Jellyfin for Tizen");
        profile.DirectPlay.Should().HaveCount(3);
        profile.DirectPlay[0].Containers.Should().Equal("mp4", "mp4");
        profile.DirectPlay[1].VideoCodecs.Should().Equal("h264", "hevc");
        profile.DirectPlay[1].AudioCodecs.Should().Contain("dts").And.Contain("truehd");
        profile.DirectPlay[2].VideoCodecs.Should().BeEmpty();
        profile.TranscodeVideoCodecs.Should().Equal("h264", "hevc");
        profile.TranscodeAudioCodecs.Should().Equal("aac", "ac3");
        var h264 = profile.CodecLimits.Single(limit => limit.Codec == "h264");
        (h264.MaxLevel, h264.MaxBitDepth, h264.MaxWidth, h264.MaxHeight).Should().Be((51, 8, 3840, 2160));
        h264.Profiles.Should().Equal("high", "main", "baseline", "constrained baseline");
        profile.CodecLimits.Single(limit => limit.Codec == "hevc").MaxBitDepth.Should().Be(10);
        profile.HdrFormats.Should().Equal(HdrFormat.Hdr10, HdrFormat.Hlg);
        profile.SubtitleFormats.Should().Equal("subrip", "ass");
        profile.ExternalSubtitleFormats.Should().Equal("vtt");
        (profile.MaxWidth, profile.MaxHeight, profile.MaxBitrate, profile.MaxAudioChannels).Should().Be((3840, 2160, 100_000_000L, 6));
        request.MaxBitrate.Should().Be(120_000_000);
        request.StartPositionMs.Should().Be(30_000);
        request.AudioStreamIndex.Should().Be(2);
        request.SubtitleStreamIndex.Should().BeNull();
    }

    /// <summary>Verifies the decision through the mapped profile: an H.264 High file with DTS in MKV is a direct stream, its reasons in Jellyfin's names.</summary>
    [Fact]
    public void ToRequest_ThenDecide_DtsInMkvIsADirectStreamWithJellyfinReasons()
    {
        // Arrange
        var body = JsonSerializer.Deserialize<PlaybackInfoDto>(TizenLike, CompatJson.Options)! with { AudioStreamIndex = null };
        var source = new PlaybackSource(
            "mkv",
            [
                new MediaStreamDto { Index = 0, Kind = MediaStreamKind.Video, Codec = "h264", Profile = "High", Level = 41, BitDepth = 8, Width = 1920, Height = 1080, Hdr = HdrFormat.Sdr },
                new MediaStreamDto { Index = 1, Kind = MediaStreamKind.Audio, Codec = "dts", Channels = 6, IsDefault = true },
            ],
            null,
            null);

        // Act
        var decision = PlaybackDecider.Decide(source, CompatDeviceProfiles.ToRequest(body, null, null, null, null));

        // Assert
        decision.Method.Should().Be(PlayMethod.DirectPlay, "an empty AudioCodec in the MKV profile means any audio codec");
        var strict = body with { DeviceProfile = body.DeviceProfile! with { DirectPlayProfiles = [new JellyfinDirectPlayProfile("mkv", "h264", "aac", "Video")] } };
        var remux = PlaybackDecider.Decide(source, CompatDeviceProfiles.ToRequest(strict, null, null, null, null));
        remux.Method.Should().Be(PlayMethod.DirectStream);
        CompatDeviceProfiles.ToTranscodeReasons(remux.Reasons).Should().Equal("AudioCodecNotSupported");
    }

    /// <summary>Verifies the defaults: no range condition allows every HDR format; the query fills what the body leaves out; direct play can be switched off.</summary>
    [Fact]
    public void ToRequest_SparseProfileAndQuery_UsesDefaults()
    {
        // Arrange
        var body = new PlaybackInfoDto
        {
            EnableDirectPlay = false,
            DeviceProfile = new JellyfinDeviceProfile { DirectPlayProfiles = [new("mp4", null, null, "Video")] },
        };

        // Act
        var request = CompatDeviceProfiles.ToRequest(body, 8_000_000, 600_000_000, 1, 3);

        // Assert
        request.DeviceProfile.DirectPlay.Should().BeEmpty();
        request.DeviceProfile.HdrFormats.Should().HaveCount(4);
        request.DeviceProfile.TranscodeVideoCodecs.Should().Equal("h264");
        request.DeviceProfile.TranscodeAudioCodecs.Should().Equal("aac");
        (request.MaxBitrate, request.StartPositionMs, request.AudioStreamIndex, request.SubtitleStreamIndex).Should().Be((8_000_000L, 60_000L, 1, 3));
    }

    /// <summary>Verifies the reason names, one for each Stratos reason.</summary>
    [Fact]
    public void ToTranscodeReasons_EveryReason_HasAJellyfinName()
    {
        // Arrange
        string[] all =
        [
            PlaybackReasons.ContainerNotSupported, PlaybackReasons.VideoCodecNotSupported, PlaybackReasons.VideoProfileNotSupported,
            PlaybackReasons.VideoLevelNotSupported, PlaybackReasons.VideoResolutionNotSupported, PlaybackReasons.VideoBitDepthNotSupported,
            PlaybackReasons.VideoFrameRateNotSupported, PlaybackReasons.HdrFormatNotSupported, PlaybackReasons.AudioCodecNotSupported,
            PlaybackReasons.AudioChannelsNotSupported, PlaybackReasons.BitrateTooHigh, PlaybackReasons.SubtitleFormatNotSupported,
        ];

        // Act
        var names = CompatDeviceProfiles.ToTranscodeReasons([.. all, "somethingNew"]);

        // Assert
        names.Should().HaveCount(all.Length);
        names.Should().Contain("VideoRangeTypeNotSupported").And.Contain("ContainerBitrateExceedsLimit").And.Contain("VideoFramerateNotSupported");
    }
}
