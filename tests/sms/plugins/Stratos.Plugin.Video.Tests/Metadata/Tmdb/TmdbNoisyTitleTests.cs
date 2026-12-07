// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk.Items;
using Stratos.Sdk;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>
/// Tests the matching of noisy folder names against hand-written TMDb search answers (GAPS #100, D17): the names are the
/// ones of the test server's unmatched series. A show is matched to the right series or left unmatched, never to another one.
/// </summary>
public sealed class TmdbNoisyTitleTests
{
    private const string DetailsId = "910001";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies how a folder title is cleaned for the search.</summary>
    /// <param name="title">The folder title.</param>
    /// <param name="plainYearAllowed">Whether a year without brackets is a year (series).</param>
    /// <param name="expectedTitle">The title to search for.</param>
    /// <param name="expectedYear">The year taken out, or <c>null</c>.</param>
    [Theory]
    [InlineData("Long Way Up 2020)", true, "Long Way Up", 2020)]
    [InlineData("Dark Mater 2004", true, "Dark Mater", 2004)]
    [InlineData("Dark Matter (2015)", false, "Dark Matter", 2015)]
    [InlineData("Blade Runner 2049", false, "Blade Runner 2049", null)]
    [InlineData("2012", true, "2012", null)]
    [InlineData("Star Trek -The Animated Series", true, "Star Trek -The Animated Series", null)]
    [InlineData("The 100", true, "The 100", null)]
    public void Clean_NoisyTitle_StripsYearAndStrayBrackets(string title, bool plainYearAllowed, string expectedTitle, int? expectedYear)
    {
        // Act
        var (cleaned, year) = TitleMatching.Clean(title, plainYearAllowed);

        // Assert
        cleaned.Should().Be(expectedTitle);
        year.Should().Be(expectedYear);
    }

    /// <summary>Verifies the similarity of titles that must match and of titles that must not.</summary>
    /// <param name="wanted">The folder title.</param>
    /// <param name="found">The TMDb title.</param>
    /// <param name="matches">Whether the hit is accepted.</param>
    [Theory]
    [InlineData("Star Trek Deep Space 9", "Star Trek: Deep Space Nine", true)]
    [InlineData("StarGate SG1", "Stargate SG-1", true)]
    [InlineData("Dark Mater", "Dark Matter", true)]
    [InlineData("How I Meet Your Mother", "How I Met Your Mother", true)]
    [InlineData("The Orville", "Orville", true)]
    [InlineData("Star Trek The Original Series", "Star Trek: Voyager", false)]
    [InlineData("Star Trek The Original Series", "Star Trek", false)]
    [InlineData("Lost", "Last", false)]
    [InlineData("Heroes", "Heroes Reborn", false)]
    [InlineData("Fringe", "Fringe Division", false)]
    public void Similarity_Titles_AcceptsOnlyCloseOnes(string wanted, string found, bool matches)
    {
        // Act
        var score = TitleMatching.Similarity(wanted, found);

        // Assert
        (score >= TitleMatching.Threshold).Should().Be(matches);
    }

    /// <summary>Verifies the other spellings of a number that are searched.</summary>
    [Fact]
    public void Variants_NumberInTitle_SpellsItBothWays()
    {
        TitleMatching.Variants("Star Trek Deep Space 9").Should().Equal("Star Trek Deep Space Nine");
        TitleMatching.Variants("Ocean Eight").Should().Equal("Ocean 8");
        TitleMatching.Variants("Fringe").Should().BeEmpty();
    }

    /// <summary>Verifies that a typo in the folder name still finds the show, with one search.</summary>
    [Fact]
    public async Task GetMetadataAsync_TypoInFolderName_MatchesTheShow()
    {
        // Arrange
        using var host = Host(Page(("Dark Matter", "2015-07-31")), forQuery: "Dark%20Mater");

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Dark Mater")), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("/search/tv").Should().Be(1);
    }

    /// <summary>Verifies that a title with a missing letter matches ("How I Meet Your Mother").</summary>
    [Fact]
    public async Task GetMetadataAsync_WrongVerbForm_MatchesTheShow()
    {
        using var host = Host(Page(("How I Met Your Mother", "2005-09-19")), forQuery: "How%20I%20Meet");

        var result = await host.Provider.GetMetadataAsync(Ask(Series("How I Meet Your Mother")), Ct);

        result.IsFound.Should().BeTrue();
    }

    /// <summary>Verifies that a year with a stray bracket is taken out of the query and used as the year.</summary>
    [Fact]
    public async Task GetMetadataAsync_TrailingYearWithStrayBracket_SearchesWithTheYear()
    {
        // Arrange
        using var host = Host(Page(("Long Way Up", "2020-09-25")), forQuery: "query=Long%20Way%20Up&");

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Long Way Up 2020)")), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Requests[0].PathAndQuery.Should().Contain("query=Long%20Way%20Up&").And.Contain("first_air_date_year=2020");
    }

    /// <summary>Verifies that "9" is also searched as "Nine" when the first search finds nothing.</summary>
    [Fact]
    public async Task GetMetadataAsync_DigitInTitle_TriesTheNumberWord()
    {
        // Arrange
        using var host = Host(Page(("Star Trek: Deep Space Nine", "1993-01-03")), forQuery: "Deep%20Space%20Nine");
        host.Handler.On("search/tv", Status(System.Net.HttpStatusCode.NotFound));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Star Trek Deep Space 9")), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("Deep%20Space%209").Should().Be(1);
        host.Handler.Count("Deep%20Space%20Nine").Should().BeGreaterThan(0);
    }

    /// <summary>Verifies that the closest title wins over TMDb's first hit.</summary>
    [Fact]
    public async Task GetMetadataAsync_ClosestTitleIsNotFirst_TakesTheClosest()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/tv", Text("""{ "page": 1, "results": [ { "id": 111, "name": "Heroes Reborn", "first_air_date": "2015-09-24" }, { "id": 910001, "name": "Heroes", "first_air_date": "2006-09-25" } ] }"""));
        host.Handler.On("tv/910001", Json("tv-910001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Heroes")), Ct);

        // Assert
        result.Metadata!.ExternalIds.Tmdb.Should().Be(DetailsId);
        host.Handler.Count("tv/111").Should().Be(0);
    }

    /// <summary>Verifies the rule: when no hit is close, the show stays unmatched and no details are fetched.</summary>
    /// <param name="folder">The folder title.</param>
    [Theory]
    [InlineData("Star Trek The Original Series")]
    [InlineData("Lost")]
    public async Task GetMetadataAsync_NoCloseTitle_IsNotFound(string folder)
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On(
            "search/tv",
            Text("""{ "page": 1, "results": [ { "id": 111, "name": "Star Trek: Voyager", "first_air_date": "1995-01-16" }, { "id": 112, "name": "Last", "first_air_date": "2010-03-01" } ] }"""));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series(folder)), Ct);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
        host.Handler.Requests.Should().OnlyContain(request => request.PathAndQuery.Contains("/search/tv", StringComparison.Ordinal));
    }

    /// <summary>Verifies that a movie title ending in a number keeps it (only a bracketed year is taken out).</summary>
    [Fact]
    public async Task GetMetadataAsync_MovieTitleEndsInNumber_KeepsIt()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Text("""{ "page": 1, "results": [ { "id": 900001, "title": "Blade Runner 2049", "release_date": "2017-10-04" } ] }"""));
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(new ItemIdentity(ItemKind.Movie, "Blade Runner 2049") { ExternalIds = ExternalIdsDto.Empty }), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Requests[0].PathAndQuery.Should().Contain("query=Blade%20Runner%202049");
    }

    /// <summary>Verifies that the plain titles of the test server's unmatched series (D25) find their show, with and without the folder year.</summary>
    /// <param name="folder">The series title as the scanner stored it.</param>
    /// <param name="year">The stored year, or 0.</param>
    /// <param name="tmdbName">The title TMDb answers with.</param>
    /// <param name="airDate">The first air date TMDb answers with.</param>
    [Theory]
    [InlineData("Fringe", 2008, "Fringe", "2008-09-09")]
    [InlineData("Fringe", 0, "Fringe", "2008-09-09")]
    [InlineData("Heroes", 0, "Heroes", "2006-09-25")]
    [InlineData("The Orville", 2017, "The Orville", "2017-09-10")]
    [InlineData("Caprica", 2010, "Caprica", "2010-01-22")]
    [InlineData("Andromeda", 2000, "Andromeda", "2000-10-02")]
    [InlineData("Battlestar Galactica", 2004, "Battlestar Galactica", "2004-10-18")]
    [InlineData("Battlestar Galactica", 2003, "Battlestar Galactica", "2004-10-18")]
    [InlineData("How I Meet Your Mother", 0, "How I Met Your Mother", "2005-09-19")]
    [InlineData("Star Trek Voyager", 0, "Star Trek: Voyager", "1995-01-16")]
    [InlineData("StarGate SG1", 0, "Stargate SG-1", "1997-07-27")]
    [InlineData("Star Trek -The Animated Series", 0, "Star Trek: The Animated Series", "1973-09-08")]
    [InlineData("Long Way Up 2020)", 0, "Long Way Up", "2020-09-25")]
    public async Task GetMetadataAsync_PlainTitleOfUnmatchedSeries_IsMatched(string folder, int year, string tmdbName, string airDate)
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/tv", Text(Page((tmdbName, airDate))));
        host.Handler.On($"tv/{DetailsId}", Json("tv-910001.json"));
        var identity = year == 0 ? Series(folder) : Series(folder) with { Year = year };

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(identity), Ct);

        // Assert
        result.IsFound.Should().BeTrue();
        result.Metadata!.ExternalIds.Tmdb.Should().Be(DetailsId);
    }

    private static Func<HttpResponseMessage> Text(string json) => () => JsonText(json);

    private static ItemIdentity Series(string title) => new(ItemKind.Series, title) { ExternalIds = ExternalIdsDto.Empty };

    private static MetadataRequest Ask(ItemIdentity item) => new(item) { Language = "en" };

    private static string Page(params (string Name, string Date)[] hits) =>
        "{ \"page\": 1, \"results\": [ "
        + string.Join(", ", hits.Select(hit => $"{{ \"id\": {DetailsId}, \"name\": \"{hit.Name}\", \"original_name\": \"{hit.Name}\", \"first_air_date\": \"{hit.Date}\" }}"))
        + " ] }";

    // A host whose TV search answers with the page only for queries containing the text; every other search is a 404.
    private static TmdbTestHost Host(string page, string forQuery)
    {
        var host = TmdbTestHost.Create();
        host.Handler.On(forQuery, Text(page));
        host.Handler.On($"tv/{DetailsId}", Json("tv-910001.json"));
        return host;
    }
}
