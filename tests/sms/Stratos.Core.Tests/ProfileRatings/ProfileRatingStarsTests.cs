// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.ProfileRatings;

namespace Stratos.Core.Tests.ProfileRatings;

/// <summary>Tests for <see cref="ProfileRatingStars"/>: the half-star scale of a profile's rating (VID-08.5a).</summary>
public sealed class ProfileRatingStarsTests
{
    /// <summary>Verifies that half steps from 0.5 to 5.0 convert to halves 1 to 10.</summary>
    /// <param name="stars">The stars given.</param>
    /// <param name="halves">The stored halves expected.</param>
    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(3.5, 7)]
    [InlineData(5.0, 10)]
    public void TryToHalves_HalfStep_ReturnsHalves(double stars, int halves)
    {
        // Act
        var ok = ProfileRatingStars.TryToHalves(stars, out var result);

        // Assert
        ok.Should().BeTrue();
        result.Should().Be(halves);
    }

    /// <summary>Verifies that stars off the scale or off a half step are refused.</summary>
    /// <param name="stars">The stars given.</param>
    [Theory]
    [InlineData(0.0)]
    [InlineData(5.5)]
    [InlineData(3.25)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void TryToHalves_OffTheScale_ReturnsFalse(double stars)
    {
        // Act
        var ok = ProfileRatingStars.TryToHalves(stars, out _);

        // Assert
        ok.Should().BeFalse();
    }
}
