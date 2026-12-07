// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Playback;

/// <summary>
/// Snapshot tests for the playback-info contracts.
/// </summary>
public sealed class PlaybackDtoTests
{
    private static readonly Guid _itemId = Guid.Parse("0199c1a0-0000-7000-8000-000000000023");
    private static readonly Guid _sessionId = Guid.Parse("0199c1a0-0000-7000-8000-000000000030");
    private static readonly DateTimeOffset _expiresAt = new(2026, 10, 10, 11, 0, 0, TimeSpan.Zero);

    private static DeviceProfileDto CreateProfile() => new()
    {
        Name = "samsung-tizen",
        DirectPlay =
        [
            new DirectPlayProfileDto(["mkv", "mp4"], ["h264", "hevc"], ["aac", "ac3", "eac3"]),
            new DirectPlayProfileDto(["mp3", "flac"], [], ["mp3", "flac"]),
        ],
        TranscodeVideoCodecs = ["hevc", "h264"],
        TranscodeAudioCodecs = ["aac", "ac3"],
        CodecLimits = [new CodecLimitDto("hevc", 3840, 2160, 10, 153, 60, 80_000_000, ["Main", "Main 10"]), new CodecLimitDto("h264", MaxLevel: 51)],
        HdrFormats = [HdrFormat.Hdr10, HdrFormat.Hdr10Plus, HdrFormat.Hlg],
        SubtitleFormats = ["subrip", "webvtt"],
        MaxWidth = 3840,
        MaxHeight = 2160,
        MaxBitrate = 120_000_000,
        MaxAudioChannels = 6,
    };

    /// <summary>
    /// Verifies the wire form of a playback-info request with a full device profile.
    /// </summary>
    [Fact]
    public void Serialize_PlaybackInfoRequest_MatchesSnapshot()
    {
        // Arrange
        var request = new PlaybackInfoRequest(CreateProfile(), 600_000, 1, 2, 20_000_000);

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "deviceProfile": {
                "name": "samsung-tizen",
                "directPlay": [
                  { "containers": [ "mkv", "mp4" ], "videoCodecs": [ "h264", "hevc" ], "audioCodecs": [ "aac", "ac3", "eac3" ] },
                  { "containers": [ "mp3", "flac" ], "videoCodecs": [], "audioCodecs": [ "mp3", "flac" ] }
                ],
                "transcodeVideoCodecs": [ "hevc", "h264" ],
                "transcodeAudioCodecs": [ "aac", "ac3" ],
                "codecLimits": [
                  {
                    "codec": "hevc", "maxWidth": 3840, "maxHeight": 2160, "maxBitDepth": 10, "maxLevel": 153,
                    "maxFrameRate": 60, "maxBitrate": 80000000, "profiles": [ "Main", "Main 10" ]
                  },
                  { "codec": "h264", "maxLevel": 51 }
                ],
                "hdrFormats": [ "hdr10", "hdr10Plus", "hlg" ],
                "subtitleFormats": [ "subrip", "webvtt" ],
                "externalSubtitleFormats": [],
                "maxWidth": 3840,
                "maxHeight": 2160,
                "maxBitrate": 120000000,
                "maxAudioChannels": 6
              },
              "startPositionMs": 600000,
              "audioStreamIndex": 1,
              "subtitleStreamIndex": 2,
              "maxBitrate": 20000000
            }
            """);
    }

    /// <summary>
    /// Verifies the smallest valid request: a profile with only its required members.
    /// </summary>
    [Fact]
    public void Serialize_MinimalPlaybackInfoRequest_MatchesSnapshot()
    {
        // Arrange
        var request = new PlaybackInfoRequest(new DeviceProfileDto
        {
            Name = "desktop-mpv",
            DirectPlay = [new DirectPlayProfileDto(["mkv"], ["hevc"], ["opus"])],
            TranscodeVideoCodecs = ["h264"],
            TranscodeAudioCodecs = ["aac"],
        });

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "deviceProfile": {
                "name": "desktop-mpv",
                "directPlay": [ { "containers": [ "mkv" ], "videoCodecs": [ "hevc" ], "audioCodecs": [ "opus" ] } ],
                "transcodeVideoCodecs": [ "h264" ],
                "transcodeAudioCodecs": [ "aac" ],
                "codecLimits": [],
                "hdrFormats": [],
                "subtitleFormats": [],
                "externalSubtitleFormats": []
              }
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of the device's own report (GAPS #71) next to the profile.
    /// </summary>
    [Fact]
    public void Serialize_PlaybackInfoRequestWithDeviceCapabilities_MatchesSnapshot()
    {
        // Arrange
        var request = new PlaybackInfoRequest(CreateProfile(), DeviceCapabilities: new DeviceCapabilitiesDto
        {
            VideoCodecs = [new CodecLimitDto("hevc", 1920, 1088, 10, 153, 60, Profiles: ["Main", "Main 10"])],
            AudioCodecs = [new AudioCodecCapabilityDto("aac", 8), new AudioCodecCapabilityDto("eac3", Passthrough: true)],
            HdrFormats = [],
            Passthrough = true,
        });

        // Act
        var json = JsonSerializer.SerializeToElement(request, StratosJson.Options);

        // Assert
        JsonSnapshot.ShouldMatch(request.DeviceCapabilities, """
            {
              "videoCodecs": [
                { "codec": "hevc", "maxWidth": 1920, "maxHeight": 1088, "maxBitDepth": 10, "maxLevel": 153, "maxFrameRate": 60, "profiles": [ "Main", "Main 10" ] }
              ],
              "audioCodecs": [
                { "codec": "aac", "maxChannels": 8, "passthrough": false },
                { "codec": "eac3", "passthrough": true }
              ],
              "hdrFormats": [],
              "passthrough": true
            }
            """);
        json.GetProperty("deviceCapabilities").GetProperty("passthrough").GetBoolean().Should().BeTrue();
    }

    /// <summary>
    /// Verifies that a request from an older client, without the device's report, still reads (the report is <c>null</c>),
    /// and that a report with only some parts reads the others as "not reported".
    /// </summary>
    [Fact]
    public void Deserialize_RequestWithAndWithoutDeviceCapabilities_ReadsTheMissingPartsAsNotReported()
    {
        // Arrange
        const string Old = """
            { "deviceProfile": { "name": "android-tv-media3", "directPlay": [], "transcodeVideoCodecs": [ "h264" ], "transcodeAudioCodecs": [ "aac" ] } }
            """;
        const string Partial = """
            {
              "deviceProfile": { "name": "android-tv-media3", "directPlay": [], "transcodeVideoCodecs": [ "h264" ], "transcodeAudioCodecs": [ "aac" ] },
              "deviceCapabilities": { "videoCodecs": [ { "codec": "h264", "maxWidth": 1920, "maxHeight": 1088 } ] }
            }
            """;

        // Act
        var old = JsonSerializer.Deserialize(Old, StratosJsonContext.Default.PlaybackInfoRequest);
        var partial = JsonSerializer.Deserialize(Partial, StratosJsonContext.Default.PlaybackInfoRequest);

        // Assert
        old.Should().NotBeNull();
        old.DeviceCapabilities.Should().BeNull();
        partial.Should().NotBeNull();
        partial.DeviceCapabilities.Should().NotBeNull();
        partial.DeviceCapabilities.VideoCodecs.Should().Equal(new CodecLimitDto("h264", 1920, 1088));
        partial.DeviceCapabilities.AudioCodecs.Should().BeEmpty();
        partial.DeviceCapabilities.HdrFormats.Should().BeNull();
        partial.DeviceCapabilities.Passthrough.Should().BeFalse();
    }

    /// <summary>
    /// Verifies the wire form of a direct-play answer: absolute URL, token expiry, no reasons, no session.
    /// </summary>
    [Fact]
    public void Serialize_DirectPlayResponse_MatchesSnapshot()
    {
        // Arrange
        var response = new PlaybackInfoResponse
        {
            ItemId = _itemId,
            Method = PlayMethod.DirectPlay,
            StreamUrl = "https://sms.example.test/api/v1/items/0199c1a0-0000-7000-8000-000000000023/stream?st=signed-token",
            ExpiresAt = _expiresAt,
            ContentType = "video/x-matroska",
            Streams = [new MediaStreamDto { Index = 0, Kind = MediaStreamKind.Video, Codec = "h264", IsDefault = true }],
            DurationMs = 8_160_000,
            AudioStreamIndex = 1,
        };

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "itemId": "0199c1a0-0000-7000-8000-000000000023",
              "method": "directPlay",
              "streamUrl": "https://sms.example.test/api/v1/items/0199c1a0-0000-7000-8000-000000000023/stream?st=signed-token",
              "expiresAt": "2026-10-10T11:00:00Z",
              "contentType": "video/x-matroska",
              "reasons": [],
              "streams": [ { "index": 0, "kind": "video", "codec": "h264", "isDefault": true, "isForced": false, "isHearingImpaired": false, "needsBurnIn": false, "isExternal": false } ],
              "durationMs": 8160000,
              "audioStreamIndex": 1
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of a transcode answer: reason codes, session, and the server load hint.
    /// </summary>
    [Fact]
    public void Serialize_TranscodeResponse_MatchesSnapshot()
    {
        // Arrange
        var response = new PlaybackInfoResponse
        {
            ItemId = _itemId,
            Method = PlayMethod.Transcode,
            StreamUrl = "https://sms.example.test/api/v1/items/0199c1a0-0000-7000-8000-000000000023/stream/master.m3u8?st=signed-token",
            ExpiresAt = _expiresAt,
            ContentType = "application/vnd.apple.mpegurl",
            Reasons = [PlaybackReasons.VideoCodecNotSupported, PlaybackReasons.BitrateTooHigh],
            DurationMs = 8_160_000,
            AudioStreamIndex = 1,
            SubtitleStreamIndex = 2,
            SessionId = _sessionId,
            Load = new ServerLoadDto(3, 1),
            Quality = PlaybackQualities.P720,
            TargetBitrateBps = 4_000_000,
        };

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "itemId": "0199c1a0-0000-7000-8000-000000000023",
              "method": "transcode",
              "streamUrl": "https://sms.example.test/api/v1/items/0199c1a0-0000-7000-8000-000000000023/stream/master.m3u8?st=signed-token",
              "expiresAt": "2026-10-10T11:00:00Z",
              "contentType": "application/vnd.apple.mpegurl",
              "reasons": [ "videoCodecNotSupported", "bitrateTooHigh" ],
              "streams": [],
              "durationMs": 8160000,
              "audioStreamIndex": 1,
              "subtitleStreamIndex": 2,
              "sessionId": "0199c1a0-0000-7000-8000-000000000030",
              "load": { "activeStreams": 3, "transcodeSlotsFree": 1 },
              "quality": "720p",
              "targetBitrateBps": 4000000
            }
            """);
    }

    /// <summary>
    /// Verifies that optional collections missing from the JSON are read as empty, never as
    /// <c>null</c>, for a device profile sent by a non-.NET client and for a response.
    /// </summary>
    [Fact]
    public void Deserialize_ProfileAndResponseWithoutOptionalCollections_ReadsThemAsEmpty()
    {
        // Arrange
        const string ProfileJson = """
            { "name": "webos", "directPlay": [], "transcodeVideoCodecs": [ "h264" ], "transcodeAudioCodecs": [ "aac" ] }
            """;
        const string ResponseJson = """
            { "itemId": "0199c1a0-0000-7000-8000-000000000023", "method": "directPlay", "streamUrl": "https://sms.example.test/s", "expiresAt": "2026-10-10T11:00:00Z", "contentType": "video/mp4" }
            """;

        // Act
        var profile = JsonSerializer.Deserialize<DeviceProfileDto>(ProfileJson, StratosJson.Options);
        var response = JsonSerializer.Deserialize(ResponseJson, StratosJsonContext.Default.PlaybackInfoResponse);

        // Assert
        profile.Should().NotBeNull();
        profile.CodecLimits.Should().BeEmpty();
        profile.HdrFormats.Should().BeEmpty();
        profile.SubtitleFormats.Should().BeEmpty();
        response.Should().NotBeNull();
        response.Reasons.Should().BeEmpty();
        response.Streams.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that the stream URL, which carries the stream token, stays out of the text form.
    /// </summary>
    [Fact]
    public void ToString_PlaybackInfoResponse_LeavesTheStreamUrlOut()
    {
        // Arrange
        var response = new PlaybackInfoResponse
        {
            ItemId = _itemId,
            Method = PlayMethod.DirectPlay,
            StreamUrl = "https://sms.example.test/stream?st=signed-token",
            ExpiresAt = _expiresAt,
            ContentType = "video/mp4",
        };

        // Act
        var text = response.ToString();

        // Assert
        text.Should().NotContain("signed-token").And.NotContain("sms.example.test");
        text.Should().Contain(_itemId.ToString()).And.Contain("DirectPlay");
    }

    /// <summary>
    /// Verifies that the reason codes are unique camelCase strings, since clients compare them as text.
    /// </summary>
    [Fact]
    public void PlaybackReasons_Codes_AreUniqueCamelCase()
    {
        // Arrange
        var codes = typeof(PlaybackReasons).GetFields()
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        // Assert
        codes.Should().HaveCountGreaterThan(5).And.OnlyHaveUniqueItems();
        codes.Should().AllSatisfy(code => code.Should().MatchRegex("^[a-z][a-zA-Z]+$"));
    }
}
