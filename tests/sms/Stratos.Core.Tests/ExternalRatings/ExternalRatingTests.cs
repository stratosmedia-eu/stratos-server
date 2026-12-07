// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.ExternalRatings;

namespace Stratos.Core.Tests.ExternalRatings;

/// <summary>Tests for <see cref="ExternalRating"/>: the validation of one external rating (VID-08.3a).</summary>
public sealed class ExternalRatingTests
{
    /// <summary>Verifies that a value inside its scale, with the scale of its source, is accepted.</summary>
    [Fact]
    public void Create_ValueInsideScale_ReturnsTheRating()
    {
        // Arrange
        var itemId = Guid.CreateVersion7();

        // Act
        var result = ExternalRating.Create(itemId, ExternalRatingSource.Tmdb, 7.5, 10, 1234);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ItemId.Should().Be(itemId);
        result.Value.Source.Should().Be(ExternalRatingSource.Tmdb);
        result.Value.Value.Should().Be(7.5);
        result.Value.Scale.Should().Be(10);
        result.Value.VoteCount.Should().Be(1234);
    }

    /// <summary>Verifies that a value above the top of its scale is refused.</summary>
    [Fact]
    public void Create_ValueAboveScale_ReturnsValueInvalid()
    {
        // Act
        var result = ExternalRating.Create(Guid.CreateVersion7(), ExternalRatingSource.Imdb, 10.5, 10, null);

        // Assert
        result.Error.Should().Be(ExternalRatingErrors.ValueInvalid);
    }

    /// <summary>Verifies that a scale other than the one the source uses is refused.</summary>
    [Fact]
    public void Create_ScaleOfAnotherSource_ReturnsScaleInvalid()
    {
        // Act
        var result = ExternalRating.Create(Guid.CreateVersion7(), ExternalRatingSource.Metacritic, 70, 10, null);

        // Assert
        result.Error.Should().Be(ExternalRatingErrors.ScaleInvalid);
    }

    /// <summary>Verifies that a negative vote count is refused, while a missing one is accepted.</summary>
    [Fact]
    public void Create_NegativeVoteCount_ReturnsVoteCountInvalid()
    {
        // Act
        var negative = ExternalRating.Create(Guid.CreateVersion7(), ExternalRatingSource.Tmdb, 7, 10, -1);
        var missing = ExternalRating.Create(Guid.CreateVersion7(), ExternalRatingSource.Tmdb, 7, 10, null);

        // Assert
        negative.Error.Should().Be(ExternalRatingErrors.VoteCountInvalid);
        missing.IsSuccess.Should().BeTrue();
    }
}
