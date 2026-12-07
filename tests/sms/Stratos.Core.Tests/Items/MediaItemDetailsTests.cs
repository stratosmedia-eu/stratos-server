// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;

namespace Stratos.Core.Tests.Items;

/// <summary>Tests for the rules of <see cref="MediaItemDetails"/> (VID-08.1).</summary>
public sealed class MediaItemDetailsTests
{
    /// <summary>Verifies that an episode air date is retained.</summary>
    [Fact]
    public void Create_EpisodeAirDate_IsKept()
    {
        // Arrange
        var airDate = new DateOnly(2024, 3, 14);

        // Act
        var details = MediaItemDetails.Create(episodeAirDate: airDate).Value;

        // Assert
        details.EpisodeAirDate.Should().Be(airDate);
    }

    /// <summary>Verifies that a series status other than continuing or ended is refused.</summary>
    [Fact]
    public void Create_UnknownSeriesStatus_IsRefused()
    {
        // Act
        var result = MediaItemDetails.Create(seriesStatus: "cancelled");

        // Assert
        result.Error.Should().Be(MediaItemErrors.SeriesStatusInvalid);
    }

    /// <summary>Verifies that a last air date before the first one is refused, and that equal dates are fine.</summary>
    [Fact]
    public void Create_LastAirBeforeFirst_IsRefusedAndEqualDatesAreFine()
    {
        // Act
        var backwards = MediaItemDetails.Create(firstAirDate: new DateOnly(2010, 1, 1), lastAirDate: new DateOnly(2009, 1, 1));
        var sameDay = MediaItemDetails.Create(firstAirDate: new DateOnly(2010, 1, 1), lastAirDate: new DateOnly(2010, 1, 1));

        // Assert
        backwards.Error.Should().Be(MediaItemErrors.AirDatesInvalid);
        sameDay.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that the original language is lower-cased and that a code of another length is refused.</summary>
    [Fact]
    public void Create_OriginalLanguage_IsLowerCasedAndOtherLengthsAreRefused()
    {
        // Act
        var english = MediaItemDetails.Create(originalLanguage: " EN ");
        var tooLong = MediaItemDetails.Create(originalLanguage: "engl");

        // Assert
        english.Value.OriginalLanguage.Should().Be("en");
        tooLong.Error.Should().Be(MediaItemErrors.OriginalLanguageInvalid);
    }

    /// <summary>Verifies that popularity must be finite and not negative, and vote counts not negative.</summary>
    [Fact]
    public void Create_NegativeOrInfinitePopularityOrVotes_AreRefused()
    {
        // Act and assert
        MediaItemDetails.Create(popularity: -1).Error.Should().Be(MediaItemErrors.PopularityInvalid);
        MediaItemDetails.Create(popularity: double.PositiveInfinity).Error.Should().Be(MediaItemErrors.PopularityInvalid);
        MediaItemDetails.Create(popularity: double.NaN).Error.Should().Be(MediaItemErrors.PopularityInvalid);
        MediaItemDetails.Create(voteCount: -3).Error.Should().Be(MediaItemErrors.VoteCountInvalid);
    }

    /// <summary>Verifies that countries are upper-cased, deduplicated, and sorted, and that a non-code is refused.</summary>
    [Fact]
    public void Create_ProductionCountries_AreUpperCasedDistinctAndSorted()
    {
        // Act
        var result = MediaItemDetails.Create(productionCountries: ["us", "DE", "US"]);
        var invalid = MediaItemDetails.Create(productionCountries: ["USA"]);

        // Assert
        result.Value.ProductionCountries.Should().Equal("DE", "US");
        invalid.Error.Should().Be(MediaItemErrors.CountryInvalid);
    }

    /// <summary>Verifies that studios keep their order, blank names are dropped, and keywords are distinct and sorted.</summary>
    [Fact]
    public void Create_Lists_KeepStudioOrderDropBlanksAndSortKeywords()
    {
        // Act
        var result = MediaItemDetails.Create(
            studios: ["Warner Bros.", "  ", "Village Roadshow"],
            networks: ["AMC"],
            keywords: ["virtual reality", "Simulation", "virtual reality", ""]);

        // Assert
        result.Value.Studios.Should().Equal("Warner Bros.", "Village Roadshow");
        result.Value.Networks.Should().Equal("AMC");
        result.Value.Keywords.Should().Equal("Simulation", "virtual reality");
    }

    /// <summary>Verifies that a name longer than the limit is refused.</summary>
    [Fact]
    public void Create_OverlongStudioName_IsRefused()
    {
        // Act
        var result = MediaItemDetails.Create(studios: [new string('x', MediaItemDetails.MaxNameLength + 1)]);

        // Assert
        result.Error.Should().Be(MediaItemErrors.DetailListInvalid);
    }
}
