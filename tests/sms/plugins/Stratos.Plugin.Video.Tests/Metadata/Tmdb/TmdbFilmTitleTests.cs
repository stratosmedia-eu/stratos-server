// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>
/// Tests how films from the test server that stayed without a TMDb id (GAPS #144, E3) find their entry: number forms, edition words,
/// franchise prefixes, a typo in the last word, and the parts of the film's collection. TMDb answers are hand-written.
/// </summary>
public sealed class TmdbFilmTitleTests
{
    private const string Empty = """{ "page": 1, "results": [] }""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the numbers 3, III and the superscript are the same title, and "&amp;" is "and".</summary>
    /// <param name="wanted">The folder title.</param>
    /// <param name="found">The TMDb title.</param>
    [Theory]
    [InlineData("Alien 3", "Alien³")]
    [InlineData("Back to the Future Part 3", "Back to the Future Part III")]
    [InlineData("Rocky IV", "Rocky 4")]
    [InlineData("Cowboys And Aliens", "Cowboys & Aliens")]
    public void Similarity_OtherNumberForm_IsEqual(string wanted, string found) =>
        TitleMatching.Similarity(wanted, found).Should().Be(1.0);

    /// <summary>Verifies which edition words are dropped and which titles stay.</summary>
    /// <param name="title">The cleaned title.</param>
    /// <param name="expected">The title to search for.</param>
    [Theory]
    [InlineData("Avatar Extended IMAX", "Avatar")]
    [InlineData("Blade Runner - The Final Cut", "Blade Runner")]
    [InlineData("Aliens (Director's Cut)", "Aliens")]
    [InlineData("Extended Family", "Extended Family")]
    [InlineData("Heat", "Heat")]
    public void StripEditions_Title_DropsEditionWords(string title, string expected) =>
        TitleMatching.StripEditions(title).Should().Be(expected);

    /// <summary>Verifies the franchise prefix cut.</summary>
    [Fact]
    public void AfterPrefix_FranchiseAndTitle_ReturnsTheTitle()
    {
        TitleMatching.AfterPrefix("Batman - The Dark Knight").Should().Be("The Dark Knight");
        TitleMatching.AfterPrefix("Heat").Should().BeNull();
    }

    /// <summary>Verifies that the unmatched films of the test server now find their entry, and with which search.</summary>
    /// <param name="folder">The title as stored.</param>
    /// <param name="year">The stored year.</param>
    /// <param name="tmdbTitle">The title TMDb has.</param>
    /// <param name="releaseDate">The release date TMDb has.</param>
    /// <param name="answersOnlyQuery">The only search query TMDb answers; empty for any.</param>
    [Theory]
    [InlineData("Alien 3", 1992, "Alien³", "1992-05-22", "")]
    [InlineData("Alien Resurection", 1997, "Alien Resurrection", "1997-11-12", "query=Alien&")]
    [InlineData("Alien VS Predator", 2004, "AVP: Alien vs. Predator", "2004-08-12", "")]
    [InlineData("American Pie Reunion", 2012, "American Reunion", "2012-03-22", "")]
    [InlineData("American Pie Wedding", 2003, "American Wedding", "2003-07-24", "")]
    [InlineData("Avatar Extended IMAX", 2009, "Avatar", "2009-12-15", "query=Avatar&")]
    [InlineData("Back to the Future Part 3", 1990, "Back to the Future Part III", "1990-05-25", "")]
    [InlineData("Batman - The Dark Knight", 2008, "The Dark Knight", "2008-07-16", "query=The%20Dark%20Knight&")]
    [InlineData("Batman - The Dark Knight Rises", 2012, "The Dark Knight Rises", "2012-07-16", "query=The%20Dark%20Knight%20Rises&")]
    [InlineData("Cowboys And Aliens", 2011, "Cowboys & Aliens", "2011-07-29", "")]
    public async Task GetMetadataAsync_UnmatchedFilm_FindsTheEntry(string folder, int year, string tmdbTitle, string releaseDate, string answersOnlyQuery)
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        var hit = $$"""{ "page": 1, "results": [ { "id": 900001, "title": "{{tmdbTitle}}", "release_date": "{{releaseDate}}" } ] }""";
        if (answersOnlyQuery.Length > 0)
        {
            host.Handler.On(answersOnlyQuery, Text(hit));
            host.Handler.On("search/movie", Text(Empty));
        }
        else
        {
            host.Handler.On("search/movie", Text(hit));
        }

        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Film(folder, year)), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("movie/900001").Should().Be(1);
    }

    /// <summary>
    /// Verifies that two hits with the same title and a release year that is one off count as a tie, so TMDb's order (its popularity-weighted
    /// relevance) decides and the popular first hit wins over a later hit with the exact year (Jellyfin 12.3, PR #18343).
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SameTitleYearOneOff_PopularFirstHitWins()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On(
            "search/movie",
            Text("""{ "page": 1, "results": [ { "id": 900001, "title": "Heat", "release_date": "2004-01-01", "popularity": 90.0 }, { "id": 900002, "title": "Heat", "release_date": "2003-01-01", "popularity": 1.0 } ] }"""));
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        host.Handler.On("movie/900002", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Film("Heat", 2003)), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("movie/900001").Should().Be(1);
        host.Handler.Count("movie/900002").Should().Be(0);
    }

    /// <summary>Verifies that a hit in another year is not taken, however close the title: never a match on title alone for a typo.</summary>
    [Fact]
    public async Task GetMetadataAsync_TypoAndOtherYear_IsNotFound()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("query=Alien&", Text("""{ "page": 1, "results": [ { "id": 900001, "title": "Alien Resurrection", "release_date": "2010-01-01" } ] }"""));
        host.Handler.On("search/movie", Text(Empty));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Film("Alien Resurection", 1997)), Ct);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>Verifies that a film whose search finds nothing is picked from its collection's parts by year, with one extra request.</summary>
    [Fact]
    public async Task GetMetadataAsync_FilmInCollectionWithoutHit_TakesThePartOfItsYear()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Text(Empty));
        host.Handler.On(
            "collection/555",
            Text("""{ "id": 555, "name": "Some Collection", "parts": [ { "id": 11, "title": "First", "release_date": "1999-01-01" }, { "id": 900001, "title": "Totally Different Name", "release_date": "2004-06-01" } ] }"""));
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var item = Film("Anger Management", 2003) with { ExternalIds = new ExternalIdsDto([new KeyValuePair<string, string>(TmdbMapper.TmdbCollectionKey, "555")]) };

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(item), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("collection/555").Should().Be(1);
    }

    /// <summary>Verifies that no part in the film's year leaves the film unmatched.</summary>
    [Fact]
    public async Task GetMetadataAsync_FilmInCollectionNoPartInYear_IsNotFound()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Text(Empty));
        host.Handler.On("collection/555", Text("""{ "id": 555, "name": "C", "parts": [ { "id": 11, "title": "First", "release_date": "1999-01-01" } ] }"""));
        var item = Film("Anger Management", 2023) with { ExternalIds = new ExternalIdsDto([new KeyValuePair<string, string>(TmdbMapper.TmdbCollectionKey, "555")]) };

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(item), Ct);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
    }

    /// <summary>Verifies that a film that already matches costs no collection or fallback request.</summary>
    [Fact]
    public async Task GetMetadataAsync_MatchingFilm_AsksNothingExtra()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Text("""{ "page": 1, "results": [ { "id": 900001, "title": "Heat", "release_date": "1995-12-15" } ] }"""));
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var item = Film("Heat", 1995) with { ExternalIds = new ExternalIdsDto([new KeyValuePair<string, string>(TmdbMapper.TmdbCollectionKey, "555")]) };

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(item), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("collection/").Should().Be(0);
        host.Handler.Count("search/movie").Should().Be(1);
    }

    private static Func<HttpResponseMessage> Text(string json) => () => JsonText(json);

    private static ItemIdentity Film(string title, int year) => new(ItemKind.Movie, title) { Year = year, ExternalIds = ExternalIdsDto.Empty };

    private static MetadataRequest Ask(ItemIdentity item) => new(item) { Language = "en" };
}
