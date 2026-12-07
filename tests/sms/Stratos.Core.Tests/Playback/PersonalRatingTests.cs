// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Playback;

namespace Stratos.Core.Tests.Playback;

/// <summary>The personal rating scale: 1 to 10 shown, 0 to 100 stored (OREQ-10).</summary>
public sealed class PersonalRatingTests
{
    /// <summary>Verifies the round trip for every rating from 1 to 10.</summary>
    /// <param name="rating">The rating.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void ToStoredThenFromStored_Rating_RoundTrips(int rating)
    {
        PersonalRating.FromStored(PersonalRating.ToStored(rating).Value).Value.Should().Be(rating);
    }

    /// <summary>Verifies how other stored values read: rounded half up, never below 1.</summary>
    /// <param name="stored">The stored value.</param>
    /// <param name="expected">The rating.</param>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    [InlineData(14, 1)]
    [InlineData(15, 2)]
    [InlineData(94, 9)]
    [InlineData(95, 10)]
    [InlineData(100, 10)]
    public void FromStored_InRange_RoundsHalfUp(int stored, int expected)
    {
        PersonalRating.FromStored(stored).Value.Should().Be(expected);
    }

    /// <summary>Verifies that values outside the scales are refused with a Result error.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void FromStored_OutOfRange_ReturnsError(int value)
    {
        PersonalRating.FromStored(value).Error.Should().Be(PlaybackStateErrors.RatingInvalid);
    }

    /// <summary>Verifies that ratings outside 1 to 10 are refused.</summary>
    /// <param name="rating">The rating.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-3)]
    public void ToStored_OutOfRange_ReturnsError(int rating)
    {
        PersonalRating.ToStored(rating).Error.Should().Be(PlaybackStateErrors.RatingInvalid);
    }
}
