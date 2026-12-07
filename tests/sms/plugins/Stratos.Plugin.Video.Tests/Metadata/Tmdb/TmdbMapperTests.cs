// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>
/// Tests that TMDb's mapper drops only the value that breaks a rule of <see cref="MediaItemDetails"/>, and keeps the rest (VID-08.1).
/// </summary>
public sealed class TmdbMapperTests
{
    private const string ImageBaseUrl = "https://image.example.test/t/p/";

    /// <summary>Verifies that a language is kept only when it is a 2- or 3-letter code, lower-cased; TMDb's "xx" (no language) is dropped.</summary>
    /// <param name="language">The language as TMDb sent it.</param>
    /// <param name="expected">The language the mapper keeps, or <c>null</c>.</param>
    [Theory]
    [InlineData("xx", null)]
    [InlineData("EN", "en")]
    [InlineData("ja", "ja")]
    [InlineData("e1", null)]
    [InlineData("english", null)]
    [InlineData("  ", null)]
    public void Map_MovieLanguage_KeepsOnlyAValidCode(string language, string? expected)
    {
        // Arrange
        var movie = new TmdbMovie { Title = "Lantern", OriginalLanguage = language };

        // Act
        var metadata = TmdbMapper.Map(movie, ImageBaseUrl);

        // Assert
        metadata.OriginalLanguage.Should().Be(expected);
    }

    /// <summary>Maps movie and series taglines into provider metadata.</summary>
    [Fact]
    public void Map_Taglines_KeepsMovieAndSeriesText()
    {
        var movie = TmdbMapper.Map(new TmdbMovie { Tagline = "  Beyond the unknown.  " }, ImageBaseUrl);
        var series = TmdbMapper.Map(new TmdbSeries { Tagline = "One more night." }, ImageBaseUrl);

        movie.Tagline.Should().Be("Beyond the unknown.");
        series.Tagline.Should().Be("One more night.");
    }

    /// <summary>Verifies that a country code that is not two letters is left out and the others stay, upper-cased and in TMDb's order.</summary>
    [Fact]
    public void Map_MovieCountriesWithOneBadCode_KeepsTheOthers()
    {
        // Arrange
        var movie = new TmdbMovie
        {
            Title = "Lantern",
            ProductionCountries = [new TmdbCountry { Code = "US" }, new TmdbCountry { Code = "U1" }, new TmdbCountry { Code = "de" }],
        };

        // Act
        var metadata = TmdbMapper.Map(movie, ImageBaseUrl);

        // Assert
        metadata.ProductionCountries.Should().Equal("US", "DE");
    }

    /// <summary>Verifies that a negative popularity and a negative vote count are left out, not the whole set of details.</summary>
    [Fact]
    public void Map_MovieNegativePopularityAndVotes_LeavesThemEmpty()
    {
        // Arrange
        var movie = new TmdbMovie { Title = "Lantern", Popularity = -1, VoteCount = -5, OriginalLanguage = "en" };

        // Act
        var metadata = TmdbMapper.Map(movie, ImageBaseUrl);

        // Assert
        metadata.Popularity.Should().BeNull();
        metadata.VoteCount.Should().BeNull();
        metadata.OriginalLanguage.Should().Be("en");
    }

    /// <summary>Verifies that a studio name longer than the details allow is left out and the other studios stay.</summary>
    [Fact]
    public void Map_MovieStudioNameTooLong_KeepsTheOtherStudios()
    {
        // Arrange
        var movie = new TmdbMovie
        {
            Title = "Lantern",
            ProductionCompanies = [new TmdbCompany { Name = "Lantern Studio" }, new TmdbCompany { Name = new string('x', MediaItemDetails.MaxNameLength + 1) }, new TmdbCompany { Name = "Other" }],
        };

        // Act
        var metadata = TmdbMapper.Map(movie, ImageBaseUrl);

        // Assert
        metadata.Studios.Should().Equal("Lantern Studio", "Other");
    }

    /// <summary>Verifies that a keyword with a control character is left out and the other keywords stay.</summary>
    [Fact]
    public void Map_MovieKeywordWithControlCharacter_KeepsTheOtherKeywords()
    {
        // Arrange
        var movie = new TmdbMovie
        {
            Title = "Lantern",
            Keywords = new TmdbKeywords { Keywords = [new TmdbKeyword { Name = "lantern" }, new TmdbKeyword { Name = "bad\u0007word" }, new TmdbKeyword { Name = "keeper" }] },
        };

        // Act
        var metadata = TmdbMapper.Map(movie, ImageBaseUrl);

        // Assert
        metadata.Keywords.Should().Equal("lantern", "keeper");
    }

    /// <summary>Verifies that a series' last air date before its first one is left out, and the first date stays.</summary>
    [Fact]
    public void Map_SeriesLastAirDateBeforeFirst_LeavesOnlyTheLastDate()
    {
        // Arrange
        var series = new TmdbSeries { Name = "Lantern Series", FirstAirDate = "2020-01-01", LastAirDate = "2019-05-01", Status = "Ended" };

        // Act
        var metadata = TmdbMapper.Map(series, ImageBaseUrl);

        // Assert
        metadata.PremiereDate.Should().Be(new DateOnly(2020, 1, 1));
        metadata.LastAirDate.Should().BeNull();
        metadata.SeriesStatus.Should().Be("ended");
    }

    /// <summary>Verifies that a series' last air date after its first one is kept.</summary>
    [Fact]
    public void Map_SeriesLastAirDateAfterFirst_KeepsIt()
    {
        // Arrange
        var series = new TmdbSeries { Name = "Lantern Series", FirstAirDate = "2020-01-01", LastAirDate = "2021-06-30" };

        // Act
        var metadata = TmdbMapper.Map(series, ImageBaseUrl);

        // Assert
        metadata.LastAirDate.Should().Be(new DateOnly(2021, 6, 30));
    }
}
