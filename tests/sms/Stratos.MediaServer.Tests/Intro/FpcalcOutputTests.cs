// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Intro;

namespace Stratos.MediaServer.Tests.Intro;

/// <summary>Tests how <c>fpcalc -raw</c> output is read, and how the stretches of an episode are planned (INTRO-01).</summary>
public sealed class FpcalcOutputTests
{
    /// <summary>Verifies that signed and unsigned values, a trailing line break, and Windows line endings are read.</summary>
    [Fact]
    public void Parse_RawOutput_ReadsDurationAndPoints()
    {
        // Act
        var print = FpcalcOutput.Parse("DURATION=299\r\nFINGERPRINT=1,-1,4294967295, 2005008145\r\n");

        // Assert
        print.Should().NotBeNull();
        print!.DurationSeconds.Should().Be(299);
        print.Points.Should().Equal(1u, uint.MaxValue, uint.MaxValue, 2005008145u);
    }

    /// <summary>
    /// Verifies that output without a fingerprint, without a duration, or with a value that is not a 32-bit number is refused.
    /// </summary>
    /// <param name="text">The output.</param>
    [Theory]
    [InlineData("")]
    [InlineData("DURATION=10\n")]
    [InlineData("FINGERPRINT=1,2\n")]
    [InlineData("DURATION=10\nFINGERPRINT=1,abc\n")]
    [InlineData("DURATION=10\nFINGERPRINT=99999999999\n")]
    [InlineData("DURATION=10\nFINGERPRINT=\n")]
    public void Parse_Unreadable_ReturnsNull(string text) => FpcalcOutput.Parse(text).Should().BeNull();

    /// <summary>Verifies that the stored Base64 form round-trips every value, signed range included.</summary>
    [Fact]
    public void PackAndUnpack_Points_RoundTrip()
    {
        // Arrange
        uint[] points = [0, 1, 0x80000000, uint.MaxValue, 123456789];

        // Act
        var region = new FingerprintRegion(FingerprintRegion.Intro, 0, 1000, FingerprintRegion.Pack(points));

        // Assert
        region.Unpack().Should().Equal(points);
    }

    /// <summary>
    /// Verifies the stretches: ten minutes from the start and five from the end of a long episode, one stretch only for a
    /// short one, and stretches that never overlap.
    /// </summary>
    /// <param name="durationMs">The episode length.</param>
    /// <param name="introLength">Expected length of the intro stretch.</param>
    /// <param name="creditsStart">Expected start of the credits stretch, or -1 for none.</param>
    [Theory]
    [InlineData(2_700_000, 600_000, 2_400_000)]
    [InlineData(700_000, 600_000, 600_000)]
    [InlineData(605_000, 600_000, -1)]
    [InlineData(120_000, 120_000, -1)]
    public void Plan_Episode_TakesTheStartAndTheEndWithoutOverlap(long durationMs, long introLength, long creditsStart)
    {
        // Act
        var plan = FingerprintJobHandler.Plan(durationMs, 10, 5);

        // Assert
        plan[0].Should().Be((FingerprintRegion.Intro, 0L, introLength));
        if (creditsStart < 0)
        {
            plan.Should().HaveCount(1);
        }
        else
        {
            plan[1].Should().Be((FingerprintRegion.Credits, creditsStart, durationMs - creditsStart));
        }
    }
}
