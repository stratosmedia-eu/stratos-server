// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Items;

/// <summary>Tests for the rules of <see cref="MediaStream"/>.</summary>
public sealed class MediaStreamTests
{
    /// <summary>Verifies that a video stream keeps every video value, with codec and language in lower case.</summary>
    [Fact]
    public void Create_VideoStream_KeepsVideoValues()
    {
        // Act
        var stream = MediaStream.Create(
            0,
            MediaStreamKind.Video,
            " HEVC ",
            profile: " Main 10 ",
            level: 153,
            bitrate: 24_000_000,
            language: " ENG ",
            title: " Feature ",
            isDefault: true,
            width: 3840,
            height: 2160,
            frameRate: 23.976,
            bitDepth: 10,
            hdr: HdrFormat.DolbyVision).Value;

        // Assert
        stream.Index.Should().Be(0);
        stream.Kind.Should().Be(MediaStreamKind.Video);
        stream.Codec.Should().Be("hevc");
        stream.Profile.Should().Be("Main 10");
        stream.Level.Should().Be(153);
        stream.Bitrate.Should().Be(24_000_000);
        stream.Language.Should().Be("eng");
        stream.Title.Should().Be("Feature");
        stream.IsDefault.Should().BeTrue();
        stream.IsForced.Should().BeFalse();
        stream.Width.Should().Be(3840);
        stream.Height.Should().Be(2160);
        stream.FrameRate.Should().Be(23.976);
        stream.BitDepth.Should().Be(10);
        stream.Hdr.Should().Be(HdrFormat.DolbyVision);
        stream.Channels.Should().BeNull();
        stream.SampleRate.Should().BeNull();
    }

    /// <summary>Verifies that an audio stream keeps its audio values.</summary>
    [Fact]
    public void Create_AudioStream_KeepsAudioValues()
    {
        // Act
        var stream = MediaStream.Create(1, MediaStreamKind.Audio, "eac3", language: "pt-BR", channels: 6, sampleRate: 48_000).Value;

        // Assert
        stream.Language.Should().Be("pt-br");
        stream.Channels.Should().Be(6);
        stream.SampleRate.Should().Be(48_000);
        stream.Width.Should().BeNull();
    }

    /// <summary>Verifies that a subtitle stream can be forced and that blank optional texts count as missing.</summary>
    [Fact]
    public void Create_SubtitleStreamWithBlankTexts_TreatsThemAsMissing()
    {
        // Act
        var stream = MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", profile: " ", language: "", title: "  ", isForced: true).Value;

        // Assert
        stream.IsForced.Should().BeTrue();
        stream.Profile.Should().BeNull();
        stream.Language.Should().BeNull();
        stream.Title.Should().BeNull();
    }

    /// <summary>Verifies that a stream index cannot be negative.</summary>
    [Fact]
    public void Create_NegativeIndex_ReturnsIndexInvalid()
    {
        // Act
        var result = MediaStream.Create(-1, MediaStreamKind.Audio, "aac");

        // Assert
        result.Error.Should().Be(MediaStreamErrors.IndexInvalid);
    }

    /// <summary>Verifies that a stream needs a codec name without white space.</summary>
    /// <param name="codec">A missing, blank, or malformed codec name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("h 264")]
    public void Create_InvalidCodec_ReturnsCodecInvalid(string? codec)
    {
        // Act
        var result = MediaStream.Create(0, MediaStreamKind.Video, codec);

        // Assert
        result.Error.Should().Be(MediaStreamErrors.CodecInvalid);
    }

    /// <summary>Verifies that a language must look like a language tag.</summary>
    /// <param name="language">Something that is not a language tag.</param>
    [Theory]
    [InlineData("en_US")]
    [InlineData("english (forced)")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghij")]
    public void Create_InvalidLanguage_ReturnsLanguageInvalid(string language)
    {
        // Act
        var result = MediaStream.Create(0, MediaStreamKind.Audio, "aac", language: language);

        // Assert
        result.Error.Should().Be(MediaStreamErrors.LanguageInvalid);
    }

    /// <summary>Verifies that profile and title are checked for length and control characters.</summary>
    [Fact]
    public void Create_InvalidProfileOrTitle_ReturnsTextInvalid()
    {
        // Act
        var longProfile = MediaStream.Create(0, MediaStreamKind.Video, "h264", profile: new string('a', MediaStream.MaxCodecLength + 1));
        var controlTitle = MediaStream.Create(0, MediaStreamKind.Video, "h264", title: "Bad\ttitle");

        // Assert
        longProfile.Error.Should().Be(MediaStreamErrors.TextInvalid("profile"));
        controlTitle.Error.Should().Be(MediaStreamErrors.TextInvalid("title"));
    }

    /// <summary>Verifies that every number, when given, must be greater than zero.</summary>
    /// <param name="field">The member that gets the value zero.</param>
    [Theory]
    [InlineData("level")]
    [InlineData("bitrate")]
    [InlineData("width")]
    [InlineData("height")]
    [InlineData("frameRate")]
    [InlineData("bitDepth")]
    [InlineData("channels")]
    [InlineData("sampleRate")]
    public void Create_ZeroNumber_ReturnsValueInvalid(string field)
    {
        // Arrange
        var kind = field is "channels" or "sampleRate" ? MediaStreamKind.Audio : MediaStreamKind.Video;

        // Act
        var result = MediaStream.Create(
            0,
            kind,
            "codec",
            level: field == "level" ? 0 : null,
            bitrate: field == "bitrate" ? 0 : null,
            width: field == "width" ? 0 : null,
            height: field == "height" ? 0 : null,
            frameRate: field == "frameRate" ? 0 : null,
            bitDepth: field == "bitDepth" ? 0 : null,
            channels: field == "channels" ? 0 : null,
            sampleRate: field == "sampleRate" ? 0 : null);

        // Assert
        result.Error.Should().Be(MediaStreamErrors.ValueInvalid(field));
    }

    /// <summary>Verifies that a frame rate must be a real number.</summary>
    /// <param name="frameRate">A frame rate that is not a positive, finite number.</param>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-24.0)]
    public void Create_FrameRateNotFinitePositive_ReturnsValueInvalid(double frameRate)
    {
        // Act
        var result = MediaStream.Create(0, MediaStreamKind.Video, "h264", frameRate: frameRate);

        // Assert
        result.Error.Should().Be(MediaStreamErrors.ValueInvalid("frameRate"));
    }

    /// <summary>Verifies that video-only members are rejected on other kinds of stream.</summary>
    /// <param name="field">The video-only member that is set on an audio stream.</param>
    [Theory]
    [InlineData("width")]
    [InlineData("height")]
    [InlineData("frameRate")]
    [InlineData("bitDepth")]
    [InlineData("hdr")]
    public void Create_VideoMemberOnAudioStream_ReturnsNotApplicable(string field)
    {
        // Act
        var result = MediaStream.Create(
            1,
            MediaStreamKind.Audio,
            "aac",
            width: field == "width" ? 1920 : null,
            height: field == "height" ? 1080 : null,
            frameRate: field == "frameRate" ? 24 : null,
            bitDepth: field == "bitDepth" ? 8 : null,
            hdr: field == "hdr" ? HdrFormat.Sdr : null);

        // Assert
        result.Error.Should().Be(MediaStreamErrors.NotApplicable(field, MediaStreamKind.Audio));
    }

    /// <summary>Verifies that audio-only members and the forced flag are rejected on a video stream.</summary>
    [Fact]
    public void Create_AudioOrSubtitleMemberOnVideoStream_ReturnsNotApplicable()
    {
        // Act
        var channels = MediaStream.Create(0, MediaStreamKind.Video, "h264", channels: 2);
        var sampleRate = MediaStream.Create(0, MediaStreamKind.Video, "h264", sampleRate: 48_000);
        var forced = MediaStream.Create(0, MediaStreamKind.Video, "h264", isForced: true);

        // Assert
        channels.Error.Should().Be(MediaStreamErrors.NotApplicable("channels", MediaStreamKind.Video));
        sampleRate.Error.Should().Be(MediaStreamErrors.NotApplicable("sampleRate", MediaStreamKind.Video));
        forced.Error.Should().Be(MediaStreamErrors.NotApplicable("isForced", MediaStreamKind.Video));
    }

    /// <summary>Verifies that enum values outside their definition are programmer errors.</summary>
    [Fact]
    public void Create_UndefinedEnumValue_Throws()
    {
        // Act
        var badKind = () => MediaStream.Create(0, (MediaStreamKind)99, "h264");
        var badHdr = () => MediaStream.Create(0, MediaStreamKind.Video, "h264", hdr: (HdrFormat)99);

        // Assert
        badKind.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
        badHdr.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("hdr");
    }

    /// <summary>Verifies that two descriptions of the same stream are equal, so a new probe can be compared with the stored one.</summary>
    [Fact]
    public void Equals_SameFacts_IsEqual()
    {
        // Arrange
        var first = MediaStream.Create(1, MediaStreamKind.Audio, "AAC", channels: 2).Value;
        var second = MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2).Value;
        var different = MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 6).Value;

        // Assert
        first.Should().Be(second);
        first.Should().NotBe(different);
    }
}
