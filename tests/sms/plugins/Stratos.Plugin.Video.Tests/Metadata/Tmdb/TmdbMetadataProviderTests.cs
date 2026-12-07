// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests the TMDb provider against hand-written fixtures: lookups, mapping, languages, and certifications.</summary>
public sealed class TmdbMetadataProviderTests
{
    private static ExternalIdsDto Ids(params (string Provider, string Id)[] ids) =>
        new(ids.Select(pair => KeyValuePair.Create(pair.Provider, pair.Id)));

    private static ItemIdentity Movie(string title, int? year = null, ExternalIdsDto? ids = null) =>
        new(ItemKind.Movie, title) { Year = year, ExternalIds = ids ?? ExternalIdsDto.Empty };

    private static ItemIdentity Series(string title, int? year = null, ExternalIdsDto? ids = null) =>
        new(ItemKind.Series, title) { Year = year, ExternalIds = ids ?? ExternalIdsDto.Empty };

    private static ItemIdentity Season(int number, ItemIdentity series) =>
        new(ItemKind.Season, $"Season {number}") { IndexNumber = number, Parent = series };

    private static ItemIdentity Episode(int number, ItemIdentity season) =>
        new(ItemKind.Episode, $"Episode {number}") { IndexNumber = number, Parent = season };

    private static MetadataRequest Ask(ItemIdentity item, string language = "en") => new(item) { Language = language };

    /// <summary>Verifies that the provider claims exactly the four video kinds and nothing else.</summary>
    [Fact]
    public void Supports_VideoKinds_ClaimsMovieSeriesSeasonEpisodeOnly()
    {
        // Arrange
        using var host = TmdbTestHost.Create();

        // Act
        var kinds = new[] { ItemKind.Movie, ItemKind.Series, ItemKind.Season, ItemKind.Episode, ItemKind.Create("track"), ItemKind.Unknown };

        // Assert
        kinds.Select(host.Provider.Supports).Should().Equal(true, true, true, true, false, false);
        host.Provider.Name.Should().Be("tmdb");
        host.Provider.MediaType.Should().Be(MediaType.Video);
    }

    /// <summary>Verifies that without a key the provider says so and sends no HTTP request at all.</summary>
    [Fact]
    public async Task GetMetadataAsync_NoKey_IsUnavailableWithoutAnyRequest()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["ApiKey"] = null });

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("The Lantern Keepers", 2019)), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.Unavailable);
        result.Reason.Should().Contain("no TMDb API key");
        host.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies that a base address without https is refused before any request (the token would travel in clear).</summary>
    [Fact]
    public async Task GetMetadataAsync_HttpBaseUrl_IsUnavailableWithoutAnyRequest()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["BaseUrl"] = "http://tmdb.test/3/" });

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("The Lantern Keepers")), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.Unavailable);
        host.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies the search path: title and year in the query, the key only in the Bearer header, the exact title preferred, and the fields mapped.</summary>
    [Fact]
    public async Task GetMetadataAsync_MovieSearchHit_MapsDetailsAndKeepsTheKeyOutOfTheUrl()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Json("search-movie-hit.json"));
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("The Lantern Keepers", 2019)), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        var metadata = result.Metadata!;
        metadata.Title.Should().Be("The Lantern Keepers");
        metadata.OriginalTitle.Should().Be("Les Gardiens des Lanternes");
        metadata.Overview.Should().StartWith("Two lighthouse mechanics");
        metadata.Year.Should().Be(2019);
        metadata.PremiereDate.Should().Be(new DateOnly(2019, 4, 12));
        metadata.RuntimeMs.Should().Be(112 * 60_000L);
        metadata.CommunityRating.Should().BeApproximately(7.348, 0.0001);
        metadata.Genres.Should().Equal("Drama", "Mystery");
        metadata.ExternalIds.Tmdb.Should().Be("900001");
        metadata.ExternalIds.Imdb.Should().Be("tt9000001");

        var requests = host.Handler.Requests;
        requests[0].PathAndQuery.Should().Contain("/search/movie?query=The%20Lantern%20Keepers").And.Contain("year=2019");
        requests[1].PathAndQuery.Should().StartWith("/3/movie/900001?language=en&append_to_response=release_dates,images,external_ids,keywords");
        requests.Should().OnlyContain(request => request.Authorization!.Scheme == "Bearer" && request.Authorization.Parameter == TmdbTestHost.FakeKey);
        requests.Should().OnlyContain(request => !request.PathAndQuery.Contains("api_key") && !request.PathAndQuery.Contains(TmdbTestHost.FakeKey));
    }

    /// <summary>Verifies that image references are absolute https URLs, ordered with the main one first, typed, and that an odd path is dropped.</summary>
    [Fact]
    public async Task GetMetadataAsync_MovieWithImages_ReturnsReferencesOnly()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("x", ids: Ids(("tmdb", "900001")))), TestContext.Current.CancellationToken);

        // Assert
        var images = result.Metadata!.Images;
        images.Select(image => (image.Type, image.Location)).Should().Equal(
            (ImageType.Primary, "https://image.tmdb.org/t/p/original/lkPoster01.jpg"),
            (ImageType.Primary, "https://image.tmdb.org/t/p/original/lkPoster02.jpg"),
            (ImageType.Backdrop, "https://image.tmdb.org/t/p/original/lkBackdrop01.jpg"),
            (ImageType.Logo, "https://image.tmdb.org/t/p/original/lkLogo01.png"));
        images.Should().OnlyContain(image => image.IsRemote);
        images[0].Language.Should().Be("en");
        images[0].Width.Should().Be(2000);
        images[0].Height.Should().Be(3000);
        host.Handler.Requests.Should().ContainSingle("only the details request is sent; images are not downloaded");
    }

    /// <summary>Verifies the certifications of a movie: every country TMDb returns, raw value, normalized age, theatrical release first, blanks left out.</summary>
    [Fact]
    public async Task GetMetadataAsync_MovieWithCertifications_ReturnsOneRatingPerCountry()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("x", ids: Ids(("tmdb", "900001")))), TestContext.Current.CancellationToken);

        // Assert
        result.Metadata!.ContentRatings.Should().Equal(
            new MetadataContentRating("BR", "14", 14),
            new MetadataContentRating("DE", "12", 12),
            new MetadataContentRating("GB", "12A", 12),
            new MetadataContentRating("IT", "T", 0),
            new MetadataContentRating("US", "PG-13", 13),
            new MetadataContentRating("XX", "Unrated Cut", null));
    }

    /// <summary>Verifies the certifications of a series, read from <c>content_ratings</c>, including a label without an age.</summary>
    [Fact]
    public async Task GetMetadataAsync_SeriesWithContentRatings_NormalizesAgesPerCountry()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/tv", Json("search-tv-hit.json"));
        host.Handler.On("tv/910001?", Json("tv-910001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Saltmarsh Station", 2022)), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        host.Handler.Requests[0].PathAndQuery.Should().Contain("first_air_date_year=2022");
        metadata.Title.Should().Be("Saltmarsh Station");
        metadata.OriginalTitle.Should().BeNull("it does not differ from the title");
        metadata.PremiereDate.Should().Be(new DateOnly(2022, 9, 14));
        metadata.RuntimeMs.Should().BeNull();
        metadata.CommunityRating.Should().Be(8.1);
        metadata.ExternalIds.Tmdb.Should().Be("910001");
        metadata.ExternalIds.Imdb.Should().Be("tt9100001");
        metadata.ExternalIds.Tvdb.Should().Be("7100001");
        metadata.ContentRatings.Select(rating => (rating.Country, rating.Certification, rating.MinimumAge)).Should().Equal(
            ("AU", "M", 15),
            ("CA", "NR", null),
            ("DE", "12", 12),
            ("GB", "15", 15),
            ("NL", "AL", 0),
            ("RU", "16+", 16),
            ("US", "TV-14", 14));
    }

    /// <summary>Verifies that a season is looked up through its series id and season number, with no search.</summary>
    [Fact]
    public async Task GetMetadataAsync_SeasonOfKnownSeries_ReadsTheSeasonEndpoint()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("tv/910001/season/1", Json("season-910001-1.json"));
        var series = Series("Saltmarsh Station", 2022, Ids(("tmdb", "910001")));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Season(1, series)), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        metadata.Title.Should().Be("Season 1");
        metadata.Overview.Should().Be("The first winter on the line.");
        metadata.PremiereDate.Should().Be(new DateOnly(2022, 9, 14));
        metadata.ExternalIds.Tmdb.Should().Be("920001");
        metadata.ExternalIds.Tvdb.Should().Be("7200001");
        metadata.Images.Should().ContainSingle().Which.Type.Should().Be(ImageType.Primary);
        host.Handler.Requests.Should().ContainSingle().Which.PathAndQuery.Should().StartWith("/3/tv/910001/season/1?");
    }

    /// <summary>Verifies that an episode is looked up through series, season number, and episode number; the series is found by search first.</summary>
    [Fact]
    public async Task GetMetadataAsync_EpisodeOfUnknownSeries_FindsTheSeriesThenTheEpisode()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/tv", Json("search-tv-hit.json"));
        host.Handler.On("tv/910001/season/1/episode/2", Json("episode-910001-1-2.json"));
        var chain = Episode(2, Season(1, Series("Saltmarsh Station", 2022)));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(chain), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        metadata.Title.Should().Be("The Tide Table");
        metadata.RuntimeMs.Should().Be(47 * 60_000L);
        metadata.PremiereDate.Should().Be(new DateOnly(2022, 9, 21));
        metadata.ExternalIds.Imdb.Should().Be("tt9100002");
        metadata.Images.Select(image => image.Type).Should().Equal(ImageType.Thumb, ImageType.Thumb);
        host.Handler.Requests.Select(request => request.PathAndQuery).Should().SatisfyRespectively(
            first => first.Should().Contain("/search/tv?"),
            second => second.Should().StartWith("/3/tv/910001/season/1/episode/2?"));
    }

    /// <summary>
    /// Verifies that a series folder without the hyphen ("Blackish") matches TMDb's hyphenated title ("Black-ish"), so the
    /// series gets its metadata (GAPS #100: the Blackish series had no external id and its episodes showed file names).
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SeriesFolderWithoutHyphen_MatchesTheHyphenatedTitle()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/tv", Json("search-tv-black-ish-hit.json"));
        host.Handler.On("tv/910002", Json("tv-910001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("Blackish")), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.Found);
        host.Handler.Requests.Select(request => request.PathAndQuery).Should().Contain(path => path.Contains("search/tv?query=Blackish", StringComparison.Ordinal));
    }

    /// <summary>Verifies that an episode without a season number (a daily show) is not looked up and costs no request.</summary>
    [Fact]
    public async Task GetMetadataAsync_EpisodeWithoutSeasonNumber_IsNotFoundWithoutRequest()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        var season = new ItemIdentity(ItemKind.Season, "Season") { Parent = Series("Saltmarsh Station", 2022) };

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Episode(2, season)), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
        host.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies that a TMDb id on the item skips the search.</summary>
    [Fact]
    public async Task GetMetadataAsync_TmdbIdOnItem_LooksItUpDirectly()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("whatever", 1999, Ids(("tmdb", "900001")))), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Requests.Should().ContainSingle().Which.PathAndQuery.Should().StartWith("/3/movie/900001?");
    }

    /// <summary>Verifies that an IMDb id is turned into a TMDb id through <c>find</c>.</summary>
    [Fact]
    public async Task GetMetadataAsync_ImdbIdOnMovie_UsesFind()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("find/tt9000001", Json("find-imdb-movie.json"));
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("whatever", ids: Ids(("imdb", "tt9000001")))), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Requests[0].PathAndQuery.Should().Contain("find/tt9000001?external_source=imdb_id");
        host.Handler.Count("/search/").Should().Be(0);
    }

    /// <summary>Verifies that a TVDB id is turned into a TMDb id through <c>find</c> for a series.</summary>
    [Fact]
    public async Task GetMetadataAsync_TvdbIdOnSeries_UsesFind()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("find/7100001", Json("find-tvdb-tv.json"));
        host.Handler.On("tv/910001?", Json("tv-910001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("whatever", ids: Ids(("tvdb", "7100001")))), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Requests[0].PathAndQuery.Should().Contain("find/7100001?external_source=tvdb_id");
    }

    /// <summary>Verifies that a search with an empty answer is "not found", with one more try without the year and one for a typo in the last word when a year was given.</summary>
    /// <param name="year">The year of the item, or <c>null</c>.</param>
    /// <param name="expectedSearches">How many searches are sent.</param>
    [Theory]
    [InlineData(null, 1)]
    [InlineData(2019, 3)]
    public async Task GetMetadataAsync_SearchMiss_IsNotFound(int? year, int expectedSearches)
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Json("search-movie-empty.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("Nothing Like It", year)), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.NotFound);
        host.Handler.Count("/search/movie").Should().Be(expectedSearches);
    }

    /// <summary>Verifies that a year that is one off still matches after the retry without the year, and a far-off hit does not.</summary>
    [Fact]
    public async Task GetMetadataAsync_YearOneOff_MatchesOnlyTheNearHit()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("search/movie", Json("search-movie-empty.json"), Json("search-movie-year-off-by-one.json"));
        host.Handler.On("movie/900002", Json("movie-900002-en.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("Quiet Orchard", 2016)), TestContext.Current.CancellationToken);

        // Assert
        result.Metadata!.ExternalIds.Tmdb.Should().Be("900002");
        host.Handler.Count("movie/900050").Should().Be(0);
    }

    /// <summary>Verifies the language preference and the fallback: titles come in the language, an empty description is filled from English.</summary>
    [Fact]
    public async Task GetMetadataAsync_LanguageWithoutOverview_FillsTheOverviewFromEnglish()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900002?language=en-US", Json("movie-900002-en.json"));
        host.Handler.On("movie/900002", Json("movie-900002-hr.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("x", ids: Ids(("tmdb", "900002"))), "hr"), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        metadata.Title.Should().Be("Tihi voćnjak");
        metadata.OriginalTitle.Should().Be("Quiet Orchard");
        metadata.Overview.Should().StartWith("A retired surveyor");
        metadata.Genres.Should().Equal("Komedija");
        metadata.CommunityRating.Should().BeNull("nobody voted");
        metadata.RuntimeMs.Should().BeNull();
        metadata.Images.Should().BeEmpty();
        host.Handler.Requests[0].PathAndQuery.Should().Contain("language=hr").And.Contain("include_image_language=hr,en,null");
    }

    /// <summary>Verifies how a request language is written for TMDb.</summary>
    /// <param name="tag">The BCP 47 tag.</param>
    /// <param name="expected">What TMDb gets.</param>
    [Theory]
    [InlineData("hr", "hr")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("en_US", "en-US")]
    [InlineData("", "en-US")]
    [InlineData("not a language", "en-US")]
    public void Normalize_LanguageTag_IsWrittenTheTmdbWay(string tag, string expected) =>
        Stratos.Plugin.Video.Metadata.Tmdb.TmdbLanguage.Normalize(tag).Should().Be(expected);

    /// <summary>Verifies that a 404 on a direct lookup is "not found" and is remembered for a day.</summary>
    [Fact]
    public async Task GetMetadataAsync_DetailsNotFound_IsNotFoundAndRemembered()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900404", Status(System.Net.HttpStatusCode.NotFound));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900404"))));

        // Act
        var first = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        var second = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromDays(1.5));
        var third = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        new[] { first, second, third }.Select(result => result.Status).Should().OnlyContain(status => status == MetadataStatus.NotFound);
        host.Handler.Count("movie/900404").Should().Be(2, "the second answer came from memory, the third after the day passed");
    }

    /// <summary>Verifies that a rejected key (401) makes the provider unavailable, holds all requests back, and tries again after the pause; the key is never logged.</summary>
    [Fact]
    public async Task GetMetadataAsync_Unauthorized_PausesRequestsAndNeverLogsTheKey()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Status(System.Net.HttpStatusCode.Unauthorized));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900001"))));

        // Act
        var first = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        var second = await host.Provider.GetMetadataAsync(Ask(Movie("y", ids: Ids(("tmdb", "900002")))), TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromMinutes(11));
        var third = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        first.Status.Should().Be(MetadataStatus.Unavailable);
        first.Reason.Should().Contain("401").And.Contain("Read Access Token");
        second.Status.Should().Be(MetadataStatus.Unavailable);
        third.Status.Should().Be(MetadataStatus.Unavailable);
        host.Handler.Requests.Should().HaveCount(2, "the second item was held back; the third call went out after the pause");
        host.LogText.Should().NotContain(TmdbTestHost.FakeKey);
    }

    /// <summary>Verifies that a malformed JSON body is "unavailable", is not cached, and does not leak the key into the log.</summary>
    [Fact]
    public async Task GetMetadataAsync_MalformedJson_IsUnavailableAndNotCached()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", () => JsonText(Fixture("malformed.json")));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900001"))));

        // Act
        var first = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        var second = await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        first.Status.Should().Be(MetadataStatus.Unavailable);
        first.Reason.Should().Contain("could not be read");
        second.Status.Should().Be(MetadataStatus.Unavailable);
        host.Handler.Count("movie/900001").Should().Be(2);
        host.LogText.Should().NotContain(TmdbTestHost.FakeKey);
    }

    /// <summary>Verifies that a 200 answer that is not JSON (a proxy's error page) is "unavailable".</summary>
    [Fact]
    public async Task GetMetadataAsync_HtmlInsteadOfJson_IsUnavailable()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", () => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("<html>captive portal</html>", System.Text.Encoding.UTF8, "text/html") });

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("x", ids: Ids(("tmdb", "900001")))), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.Unavailable);
    }

    /// <summary>Verifies the cache: an answer is reused until its lifetime ends.</summary>
    [Fact]
    public async Task GetMetadataAsync_SameItemTwice_UsesTheCacheUntilItExpires()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900001"))));

        // Act
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromDays(6));
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        var afterSixDays = host.Handler.Count("movie/900001");
        host.Clock.Advance(TimeSpan.FromDays(2));
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        afterSixDays.Should().Be(1);
        host.Handler.Count("movie/900001").Should().Be(2, "the default lifetime is seven days");
    }

    /// <summary>Verifies TMDb's limit: a configured lifetime of a year is cut to 90 days, well under the 6 months of the terms.</summary>
    [Fact]
    public async Task GetMetadataAsync_CacheLifetimeAboveTheCap_IsCutTo90Days()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["CacheLifetime"] = "365.00:00:00" });
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900001"))));

        // Act
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromDays(89));
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        var after89Days = host.Handler.Count("movie/900001");
        host.Clock.Advance(TimeSpan.FromDays(2));
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        after89Days.Should().Be(1);
        host.Handler.Count("movie/900001").Should().Be(2);
    }

    /// <summary>Verifies that a short configured lifetime is honoured.</summary>
    [Fact]
    public async Task GetMetadataAsync_ConfiguredShortLifetime_ExpiresEarly()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["CacheLifetime"] = "00:10:00" });
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var request = Ask(Movie("x", ids: Ids(("tmdb", "900001"))));

        // Act
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromMinutes(11));
        await host.Provider.GetMetadataAsync(request, TestContext.Current.CancellationToken);

        // Assert
        host.Handler.Count("movie/900001").Should().Be(2);
    }

    /// <summary>Verifies the VID-08.1 details of a film: original language, popularity, votes, countries, companies, and keywords without repeats.</summary>
    [Fact]
    public async Task GetMetadataAsync_MovieDetails_MapsCountriesStudiosAndKeywords()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Movie("x", ids: Ids(("tmdb", "900001")))), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        metadata.OriginalLanguage.Should().Be("en");
        metadata.Popularity.Should().Be(45.2);
        metadata.VoteCount.Should().Be(1204);
        metadata.ProductionCountries.Should().Equal("US", "NZ");
        metadata.Studios.Should().Equal("Lantern Studio");
        metadata.Networks.Should().BeEmpty();
        metadata.Keywords.Should().Equal("lantern", "keeper");
        metadata.LastAirDate.Should().BeNull();
        metadata.SeriesStatus.Should().BeNull("a film has no series status");
    }

    /// <summary>Verifies the VID-08.1 details of a series: last air date, status, networks, and keywords from <c>results</c>.</summary>
    [Fact]
    public async Task GetMetadataAsync_SeriesDetails_MapsAirDatesStatusAndNetworks()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("tv/910001?", Json("tv-910001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Ask(Series("x", ids: Ids(("tmdb", "910001")))), TestContext.Current.CancellationToken);

        // Assert
        var metadata = result.Metadata!;
        metadata.LastAirDate.Should().Be(new DateOnly(2024, 6, 30));
        metadata.SeriesStatus.Should().Be("ended");
        metadata.Networks.Should().Equal("Example Network");
        metadata.Studios.Should().Equal("Studio X");
        metadata.ProductionCountries.Should().Equal("GB");
        metadata.Keywords.Should().Equal("detective");
        metadata.OriginalLanguage.Should().Be("en");
    }
}
