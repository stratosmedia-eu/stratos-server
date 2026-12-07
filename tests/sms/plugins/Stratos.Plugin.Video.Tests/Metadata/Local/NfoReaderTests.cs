// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.Video.Metadata.Local;

namespace Stratos.Plugin.Video.Tests.Metadata.Local;

/// <summary>Tests for <see cref="NfoReader"/> with hand-written documents.</summary>
public sealed class NfoReaderTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// Verifies that a <c>movie</c> document yields its titles, year, runtime, genres, ids, and rating.
    /// </summary>
    [Fact]
    public void Read_MovieDocument_ReturnsAllFields()
    {
        // Arrange
        const string Xml = """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <movie>
              <title>The Lantern Keepers</title>
              <originaltitle>Les Gardiens de la Lanterne</originaltitle>
              <sorttitle>Lantern Keepers, The</sorttitle>
              <year>2019</year>
              <premiered>2019-03-14</premiered>
              <plot>Two lighthouse keepers argue about soup.</plot>
              <runtime>104</runtime>
              <genre>Drama</genre>
              <genre>Comedy / Mystery</genre>
              <mpaa>Rated PG-13</mpaa>
              <tmdbid>4242</tmdbid>
              <uniqueid type="imdb" default="true">tt0000123</uniqueid>
              <uniqueid type="tvdb">777</uniqueid>
              <actor><name>Invented Person</name><role>Keeper</role></actor>
            </movie>
            """;

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "movie");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("The Lantern Keepers");
        metadata.OriginalTitle.Should().Be("Les Gardiens de la Lanterne");
        metadata.SortTitle.Should().Be("Lantern Keepers, The");
        metadata.Year.Should().Be(2019);
        metadata.PremiereDate.Should().Be(new DateOnly(2019, 3, 14));
        metadata.Overview.Should().Be("Two lighthouse keepers argue about soup.");
        metadata.RuntimeMs.Should().Be(104 * 60_000L);
        metadata.Genres.Should().Equal("Drama", "Comedy", "Mystery");
        metadata.ContentRatings.Should().ContainSingle().Which.Should().Be(new Stratos.Plugin.Abstractions.Metadata.MetadataContentRating("US", "PG-13", 13));
        metadata.ExternalIds.Tmdb.Should().Be("4242");
        metadata.ExternalIds.Imdb.Should().Be("tt0000123");
        metadata.ExternalIds.Tvdb.Should().Be("777");
    }

    /// <summary>
    /// Verifies that a <c>tvshow</c> document yields its fields, with the legacy <c>id</c> read as a TVDB id.
    /// </summary>
    [Fact]
    public void Read_TvShowDocument_ReturnsFields()
    {
        // Arrange
        const string Xml = "<tvshow><title>Harbour Lights</title><year>2011</year><plot>Boats.</plot><id>81189</id><certification>DE:FSK 12</certification></tvshow>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "tvshow");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Harbour Lights");
        metadata.Year.Should().Be(2011);
        metadata.ExternalIds.Tvdb.Should().Be("81189");
        metadata.ContentRatings.Should().ContainSingle().Which.MinimumAge.Should().Be(12);
        metadata.ContentRatings[0].Country.Should().Be("DE");
    }

    /// <summary>
    /// Verifies that an <c>episodedetails</c> document yields its title and air date, and the year from the date.
    /// </summary>
    [Fact]
    public void Read_EpisodeDocument_ReturnsFields()
    {
        // Arrange
        const string Xml = "<episodedetails><title>The Tide Table</title><season>1</season><episode>3</episode><aired>2011-02-01</aired><runtime>45 min</runtime></episodedetails>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "episodedetails");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("The Tide Table");
        metadata.PremiereDate.Should().Be(new DateOnly(2011, 2, 1));
        metadata.Year.Should().Be(2011);
        metadata.RuntimeMs.Should().Be(45 * 60_000L);
    }

    /// <summary>
    /// Verifies that an <c>.nfo</c> holding only a URL yields the ids in it and no title.
    /// </summary>
    [Fact]
    public void Read_UrlOnlyFile_ReturnsIds()
    {
        // Arrange
        var content = Bytes("https://www.themoviedb.org/movie/603-the-invented-one\n");

        // Act
        var metadata = NfoReader.Read(content, "movie");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().BeNull();
        metadata.ExternalIds.Tmdb.Should().Be("603");
    }

    /// <summary>
    /// Verifies that a URL line before the XML adds its ids, with the XML's own ids winning.
    /// </summary>
    [Fact]
    public void Read_UrlBeforeXml_MergesIds()
    {
        // Arrange
        var content = Bytes("https://www.imdb.com/title/tt0000999/\n<movie><title>Quiet Town</title><imdbid>tt0000123</imdbid></movie>");

        // Act
        var metadata = NfoReader.Read(content, "movie");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Quiet Town");
        metadata.ExternalIds.Imdb.Should().Be("tt0000123");
    }

    /// <summary>
    /// Verifies how <c>mpaa</c> labels with and without a country are read.
    /// </summary>
    /// <param name="label">The text of the element.</param>
    /// <param name="country">The expected country.</param>
    /// <param name="certification">The expected certification.</param>
    /// <param name="age">The expected minimum age, or -1 for none.</param>
    [Theory]
    [InlineData("Rated R", "US", "R", 17)]
    [InlineData("UK:15", "GB", "15", 15)]
    [InlineData("United States: TV-MA", "US", "TV-MA", 17)]
    [InlineData("Not Rated", "US", "Not Rated", -1)]
    public void Read_MpaaLabel_ParsesCountryAndAge(string label, string country, string certification, int age)
    {
        // Arrange
        var content = Bytes($"<movie><title>X</title><mpaa>{label}</mpaa></movie>");

        // Act
        var rating = NfoReader.Read(content, "movie")!.ContentRatings.Single();

        // Assert
        rating.Country.Should().Be(country);
        rating.Certification.Should().Be(certification);
        rating.MinimumAge.Should().Be(age < 0 ? null : age);
    }

    /// <summary>
    /// Verifies that an id that is not a number (or not <c>tt</c> and digits) is dropped.
    /// </summary>
    [Fact]
    public void Read_MalformedIds_AreDropped()
    {
        // Arrange
        var content = Bytes("<movie><title>X</title><tmdbid>12abc</tmdbid><imdbid>12345</imdbid></movie>");

        // Act
        var metadata = NfoReader.Read(content, "movie");

        // Assert
        metadata!.ExternalIds.Values.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that a <c>season</c> document yields its title, plot, year, and premiere date.
    /// </summary>
    [Fact]
    public void Read_SeasonDocument_ReturnsAllFields()
    {
        // Arrange
        const string Xml = """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <season>
              <title>Season One</title>
              <plot>Two lighthouse keepers face winter.</plot>
              <seasonnumber>1</seasonnumber>
              <year>2019</year>
              <premiered>2019-03-14</premiered>
            </season>
            """;

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "season", out var seasonNumber);

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Season One");
        metadata.Overview.Should().Be("Two lighthouse keepers face winter.");
        metadata.Year.Should().Be(2019);
        metadata.PremiereDate.Should().Be(new DateOnly(2019, 3, 14));
        seasonNumber.Should().Be(1);
    }

    /// <summary>
    /// Verifies that a <c>season</c> document without a title generates a title from <c>seasonnumber</c>.
    /// </summary>
    [Fact]
    public void Read_SeasonDocumentWithoutTitle_GeneratesTitleFromSeasonNumber()
    {
        // Arrange
        const string Xml = "<season><seasonnumber>2</seasonnumber><plot>Spring arrives.</plot></season>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "season", out var seasonNumber);

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Season 2");
        metadata.Overview.Should().Be("Spring arrives.");
        seasonNumber.Should().Be(2);
    }

    /// <summary>
    /// Verifies that a specials <c>season</c> document (season 0) generates <c>Specials</c> title.
    /// </summary>
    [Fact]
    public void Read_SeasonDocumentSpecials_GeneratesSpecialsTitle()
    {
        // Arrange
        const string Xml = "<season><seasonnumber>0</seasonnumber><plot>Behind the scenes.</plot></season>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "season", out var seasonNumber);

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Specials");
        metadata.Overview.Should().Be("Behind the scenes.");
        seasonNumber.Should().Be(0);
    }

    /// <summary>
    /// Verifies that a <c>season</c> document derives year from premiered date when year is omitted.
    /// </summary>
    [Fact]
    public void Read_SeasonDocumentYearFromPremiereDate_DerivesYear()
    {
        // Arrange
        const string Xml = "<season><title>Season 3</title><premiered>2021-09-01</premiered></season>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "season");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Season 3");
        metadata.PremiereDate.Should().Be(new DateOnly(2021, 9, 1));
        metadata.Year.Should().Be(2021);
    }

    /// <summary>
    /// Verifies that a document with a wrong root element returns <c>null</c> when reading as season.
    /// </summary>
    [Fact]
    public void Read_WrongRootForSeason_ReturnsNull()
    {
        // Arrange
        const string Xml = "<tvshow><title>Wrong</title></tvshow>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "season");

        // Assert
        metadata.Should().BeNull();
    }

    /// <summary>
    /// Verifies that movie, tvshow, and episodedetails documents return null when mismatched roots are requested.
    /// </summary>
    [Theory]
    [InlineData("<movie><title>Movie</title></movie>", "tvshow")]
    [InlineData("<movie><title>Movie</title></movie>", "episodedetails")]
    [InlineData("<tvshow><title>Show</title></tvshow>", "movie")]
    [InlineData("<tvshow><title>Show</title></tvshow>", "episodedetails")]
    [InlineData("<episodedetails><title>Ep</title></episodedetails>", "movie")]
    [InlineData("<episodedetails><title>Ep</title></episodedetails>", "tvshow")]
    public void Read_MismatchedRootElements_ReturnsNull(string xml, string expectedRoot)
    {
        // Act
        var metadata = NfoReader.Read(Bytes(xml), expectedRoot);

        // Assert
        metadata.Should().BeNull();
    }

    /// <summary>
    /// Verifies that several uniqueid types (tmdb, themoviedb, imdb, tvdb, thetvdb) are parsed and unknown types are ignored.
    /// </summary>
    [Fact]
    public void Read_MultipleUniqueIdTypes_ParsesAllSupportedProviders()
    {
        // Arrange
        const string Xml = """
            <movie>
              <title>Multi-Id Movie</title>
              <uniqueid type="tmdb">12345</uniqueid>
              <uniqueid type="imdb">tt7654321</uniqueid>
              <uniqueid type="tvdb">98765</uniqueid>
              <uniqueid type="unknown-provider">custom-999</uniqueid>
            </movie>
            """;

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "movie");

        // Assert
        metadata.Should().NotBeNull();
        metadata.ExternalIds.Tmdb.Should().Be("12345");
        metadata.ExternalIds.Imdb.Should().Be("tt7654321");
        metadata.ExternalIds.Tvdb.Should().Be("98765");
        metadata.ExternalIds.Values.Should().HaveCount(3);
    }

    /// <summary>
    /// Verifies alternate uniqueid provider alias names: 'themoviedb' and 'thetvdb'.
    /// </summary>
    [Fact]
    public void Read_UniqueIdAliases_MapsToStandardProviders()
    {
        // Arrange
        const string Xml = """
            <tvshow>
              <title>Show with Aliases</title>
              <uniqueid type="themoviedb">54321</uniqueid>
              <uniqueid type="thetvdb">67890</uniqueid>
            </tvshow>
            """;

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "tvshow");

        // Assert
        metadata.Should().NotBeNull();
        metadata.ExternalIds.Tmdb.Should().Be("54321");
        metadata.ExternalIds.Tvdb.Should().Be("67890");
    }

    /// <summary>
    /// Verifies that documents with missing fields return only the available fields, and documents with no content return null.
    /// </summary>
    [Fact]
    public void Read_MissingFields_ReturnsOnlyAvailableFieldsOrNull()
    {
        // Arrange: only title is present
        const string TitleOnly = "<movie><title>Solo Title</title></movie>";
        // Arrange: only empty/whitespace tags
        const string EmptyTags = "<movie><title>   </title><plot></plot><genre></genre></movie>";

        // Act
        var solo = NfoReader.Read(Bytes(TitleOnly), "movie");
        var empty = NfoReader.Read(Bytes(EmptyTags), "movie");

        // Assert
        solo.Should().NotBeNull();
        solo.Title.Should().Be("Solo Title");
        solo.Overview.Should().BeNull();
        solo.Year.Should().BeNull();
        solo.Genres.Should().BeEmpty();
        solo.ExternalIds.Values.Should().BeEmpty();

        empty.Should().BeNull();
    }

    /// <summary>
    /// Verifies that malformed XML returns null without throwing an exception or crashing.
    /// </summary>
    [Theory]
    [InlineData("<movie><title>Unclosed tag")]
    [InlineData("<movie><title>Mismatched</plot></movie>")]
    [InlineData("<movie><title>Tom & Jerry</title></movie>")]
    [InlineData("<")]
    [InlineData("<<<>>>")]
    public void Read_MalformedXml_ReturnsNullWithoutCrashing(string malformedXml)
    {
        // Act
        var metadata = NfoReader.Read(Bytes(malformedXml), "movie");

        // Assert
        metadata.Should().BeNull();
    }

    /// <summary>
    /// Verifies that documents containing DTDs or external entities (XXE) are refused and return null.
    /// </summary>
    [Fact]
    public void Read_DtdAndExternalEntities_NeverResolvedAndReturnsNull()
    {
        // Arrange
        const string Xxe = """
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE movie [
              <!ENTITY secret SYSTEM "file:///etc/passwd">
            ]>
            <movie>
              <title>&secret;</title>
            </movie>
            """;

        // Act
        var metadata = NfoReader.Read(Bytes(Xxe), "movie");

        // Assert
        metadata.Should().BeNull();
    }

    /// <summary>
    /// Verifies that an NFO file starting with a UTF-8 Byte Order Mark (BOM) is read successfully.
    /// </summary>
    [Fact]
    public void Read_WithUtf8Bom_SuccessfullyParsesMetadata()
    {
        // Arrange: UTF-8 BOM (\uFEFF) before XML declaration
        const string Xml = "\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?><movie><title>Movie With BOM</title><year>2024</year></movie>";

        // Act
        var metadata = NfoReader.Read(Bytes(Xml), "movie");

        // Assert
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Movie With BOM");
        metadata.Year.Should().Be(2024);
    }
}
