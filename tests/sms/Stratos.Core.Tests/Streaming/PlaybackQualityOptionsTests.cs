// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Profiles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Tests.Streaming;

/// <summary>The quality steps offered for a file (UI-IMPL-06, owner O-5).</summary>
public sealed class PlaybackQualityOptionsTests
{
    private static PlaybackSource Source(int width, int height, long? sizeBytes, long? durationMs) => new(
        "mkv",
        [new MediaStreamDto { Index = 0, Kind = MediaStreamKind.Video, Codec = "h264", Width = width, Height = height }],
        sizeBytes,
        durationMs);

    /// <summary>
    /// Verifies a 1080p file of about 10 Mbit/s: auto, original with the file's bitrate, then the tiers below it from the
    /// highest down (the 20 Mbit/s tier is above the file and left out).
    /// </summary>
    [Fact]
    public void For_1080pFileOfTenMbit_OffersAutoOriginalAndTheTiersBelow()
    {
        // Arrange
        var source = Source(1920, 1080, sizeBytes: 750_000_000, durationMs: 600_000); // 10 Mbit/s

        // Act
        var options = PlaybackQualityOptions.For(source).Options;

        // Assert
        options.Select(option => option.Name).Should().Equal("auto", "original", "1080p", "720p", "480p", "360p");
        options[0].Should().Be(new QualityOptionDto("auto", QualityOptionKind.Auto));
        options[1].Should().Be(new QualityOptionDto("original", QualityOptionKind.Original, 1080, 10_000_000));
        options[2].Should().Be(new QualityOptionDto("1080p", QualityOptionKind.Cap, 1080, 8_000_000));
    }

    /// <summary>Verifies a file with an unknown bitrate: no original, every tier up to the picture size.</summary>
    [Fact]
    public void For_UnknownBitrate_OffersNoOriginalAndEveryTierUpToThePicture()
    {
        // Act
        var options = PlaybackQualityOptions.For(Source(1280, 720, sizeBytes: null, durationMs: null)).Options;

        // Assert
        options.Select(option => option.Name).Should().Equal("auto", "720p", "480p", "360p");
    }

    /// <summary>Verifies that a file that was not probed offers auto, and original when its size and length give a bitrate.</summary>
    [Fact]
    public void For_NotProbed_OffersOnlyAutoAndOriginal()
    {
        // Act
        var options = PlaybackQualityOptions.For(new PlaybackSource("mkv", [], 1_000_000_000, 5_400_000)).Options;

        // Assert
        options.Select(option => option.Name).Should().Equal("auto", "original");
        options[1].Height.Should().BeNull();
    }

    /// <summary>
    /// Verifies the round trip with the decision: sending a step's bitrate as the cap makes the decider pick that tier, so the
    /// list never offers a step the server would answer differently.
    /// </summary>
    [Fact]
    public void For_EachCapStep_MakesTheDeciderPickThatTier()
    {
        // Arrange
        var source = Source(1920, 1080, sizeBytes: 750_000_000, durationMs: 600_000);

        foreach (var step in PlaybackQualityOptions.For(source).Options.Where(option => option.Kind == QualityOptionKind.Cap))
        {
            // Act
            var decision = PlaybackDecider.Decide(source, new PlaybackInfoRequest(AndroidTvMedia3Profile.Profile, MaxBitrate: step.MaxBitrate));

            // Assert
            decision.Method.Should().Be(PlayMethod.Transcode, step.Name);
            decision.TargetBitrateBps.Should().BeLessThanOrEqualTo(step.MaxBitrate!.Value, step.Name);
        }
    }
}
