// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Streaming.Decisions;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Hls;
using Stratos.Sdk.Playback;

namespace Stratos.MediaEngine.Tests.Hls;

/// <summary>The transcode bitrate target by output height, the source bitrate and the device cap (GAPS #117).</summary>
public sealed class HlsBitrateLadderTests
{
    /// <summary>
    /// Verifies each ladder step at and just above its height limit.
    /// </summary>
    /// <param name="height">The output height in pixels.</param>
    /// <param name="expected">The target in bits per second.</param>
    [Theory]
    [InlineData(2160, 25_000_000)]
    [InlineData(1441, 25_000_000)]
    [InlineData(1440, 16_000_000)]
    [InlineData(1081, 16_000_000)]
    [InlineData(1080, 12_000_000)]
    [InlineData(800, 12_000_000)]
    [InlineData(721, 12_000_000)]
    [InlineData(720, 5_000_000)]
    [InlineData(481, 5_000_000)]
    [InlineData(480, 2_000_000)]
    [InlineData(240, 2_000_000)]
    public void ForHeight_EachStep_ReturnsItsTarget(int height, long expected) =>
        HlsBitrateLadder.ForHeight(height).Should().Be(expected);

    /// <summary>Verifies the 120 Mbit/s Android TV cap no longer becomes the target for a 1080p source.</summary>
    [Fact]
    public void TargetFor_HugeCapAndSource1080p_UsesTheLadder() =>
        HlsBitrateLadder.TargetFor(119_616_000, 40_000_000, 1080, 2160).Should().Be(HlsBitrateLadder.Hd1080);

    /// <summary>Verifies a source with a lower bitrate than the ladder step is never encoded above its own bitrate.</summary>
    [Fact]
    public void TargetFor_LowBitrateSource_NeverAboveTheSource() =>
        HlsBitrateLadder.TargetFor(119_616_000, 3_000_000, 1080, null).Should().Be(3_000_000);

    /// <summary>Verifies a cap below the ladder step wins.</summary>
    [Fact]
    public void TargetFor_CapBelowTheStep_UsesTheCap() =>
        HlsBitrateLadder.TargetFor(8_000_000 - 384_000, 40_000_000, 1080, null).Should().Be(7_616_000);

    /// <summary>Verifies the device's height limit lowers the step of a bigger source, and unknown sizes assume 1080p.</summary>
    [Fact]
    public void TargetFor_LimitAndUnknownHeights_PicksTheOutputStep()
    {
        HlsBitrateLadder.TargetFor(100_000_000, null, 2160, 720).Should().Be(HlsBitrateLadder.Hd720);
        HlsBitrateLadder.TargetFor(100_000_000, null, null, null).Should().Be(HlsBitrateLadder.Hd1080);
    }

    /// <summary>Verifies the command carries the target as bitrate, maxrate and twice the target as buffer.</summary>
    [Fact]
    public void Build_HugeCap_UsesLadderForBitrateMaxrateAndBufsize()
    {
        // Arrange
        var directory = Path.Combine(Path.GetTempPath(), "hls-ladder");
        var input = MediaInput.FromFile(Path.Combine(directory, "film.mkv"));
        var decision = new PlaybackDecision(
            PlayMethod.Transcode, ["test"], 0, 1, null, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac", false, 3840, 2160, 119_616_000, 6);

        // Act
        var arguments = HlsCommandFactory.Build(new HlsJob(input, decision, directory, 0, 6000, false, 6, SourceVideoBitrate: 60_000_000, SourceVideoHeight: 1080)).Arguments;

        // Assert
        var target = HlsBitrateLadder.Hd1080.ToString(CultureInfo.InvariantCulture);
        Value(arguments, "-b:v").Should().Be(target);
        Value(arguments, "-maxrate:v").Should().Be(target);
        Value(arguments, "-bufsize:v").Should().Be((2 * HlsBitrateLadder.Hd1080).ToString(CultureInfo.InvariantCulture));
    }

    private static string Value(IReadOnlyList<string> arguments, string option)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == option)
            {
                return arguments[index + 1];
            }
        }

        throw new InvalidOperationException($"No {option} in the command.");
    }
}
