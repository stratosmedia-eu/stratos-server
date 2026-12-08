// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;
using Stratos.Core.ProfileRatings;
using Stratos.Core.Watchlist;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;
using ItemKind = Stratos.Sdk.ItemKind;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IItemBrowseQueries"/> must have on every database provider.
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemBrowseQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Creates the provider query over a command-log connection factory.</summary>
    /// <param name="factory">The provider connections with command recording.</param>
    /// <returns>The provider browse queries.</returns>
    protected abstract IItemBrowseQueries CreateQueries(IDbConnectionFactory factory);

    private static readonly DateTimeOffset _added = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that cache targets carry the episode's parent only when the item is visible to the profile.</summary>
    [Fact]
    public async Task GetSegmentTargetAsync_EpisodeAndFilm_ReturnsVisibleTargetsOnly()
    {
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var allowed = await SeedLibraryAsync(name: "Allowed shows", content: LibraryContent.Series);
        var films = await SeedVideoLibraryAsync("Allowed films");
        var hidden = await SeedLibraryAsync(name: "Hidden shows", content: LibraryContent.Series);
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [allowed.Id, films.Id], Cancel);
        var show = await SeedAsync(allowed, ItemKind.Series, "Show");
        var season = await SeedAsync(allowed, ItemKind.Season, "Season 1", show.Id, 1);
        var episode = await SeedAsync(allowed, ItemKind.Episode, "Episode 1", season.Id, 1);
        var film = await SeedAsync(films, ItemKind.Movie, "Film");
        var hiddenShow = await SeedAsync(hidden, ItemKind.Series, "Hidden show");
        var hiddenSeason = await SeedAsync(hidden, ItemKind.Season, "Hidden season", hiddenShow.Id, 1);
        var hiddenEpisode = await SeedAsync(hidden, ItemKind.Episode, "Hidden episode", hiddenSeason.Id, 1);

        (await queries.GetSegmentTargetAsync(episode.Id, profile, Cancel)).Should().Be(new ItemSegmentTarget { SeasonId = season.Id });
        (await queries.GetSegmentTargetAsync(film.Id, profile, Cancel)).Should().Be(new ItemSegmentTarget());
        (await queries.GetSegmentTargetAsync(hiddenEpisode.Id, profile, Cancel)).Should().BeNull();
        (await queries.GetSegmentTargetAsync(Guid.CreateVersion7(), profile, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that the views are the video libraries of the profile, with what each holds, by name.</summary>
    [Fact]
    public async Task ListViewsAsync_SeparateLibraries_ReturnVideoLibrariesWithContent()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();

        // One database serves the whole class, so the profile is given exactly the libraries of this test.
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var films = await SeedVideoLibraryAsync("B films");
        var shows = await SeedVideoLibraryAsync("A shows");
        var empty = await SeedVideoLibraryAsync("C empty");
        await SeedAsync(films, ItemKind.Movie, "A film");
        await SeedAsync(shows, ItemKind.Series, "A series");
        var music = TestDataFactory.CreateLibrary(mediaType: MediaType.Music);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(music, Cancel)).IsSuccess.Should().BeTrue();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [films.Id, shows.Id, empty.Id, music.Id], Cancel);

        // Act
        var views = await queries.ListViewsAsync(account.Profiles[0].Id, Cancel);

        // Assert
        views.Select(view => view.Name).Should().Equal("A shows", "B films", "C empty");
        views.Select(view => (view.HasMovies, view.HasSeries)).Should().Equal((false, true), (true, false), (false, false));
        views.Select(view => view.Id).Should().Equal(shows.Id, films.Id, empty.Id);
    }

    /// <summary>Verifies that a view carries the content the owner set on its library (GAPS #50).</summary>
    [Fact]
    public async Task ListViewsAsync_LibraryContent_IsOnTheView()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var films = TestDataFactory.CreateLibrary(name: $"A films {Guid.CreateVersion7():N}", content: LibraryContent.Films);
        var series = TestDataFactory.CreateLibrary(name: $"B series {Guid.CreateVersion7():N}", content: LibraryContent.Series);
        foreach (var library in new[] { films, series })
        {
            (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        }

        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [films.Id, series.Id], Cancel);

        // Act
        var views = await queries.ListViewsAsync(account.Profiles[0].Id, Cancel);

        // Assert
        views.Select(view => view.Content).Should().Equal(LibraryContent.Films, LibraryContent.Series);
    }

    /// <summary>Verifies that a profile without access to a library sees neither the view nor any item, and the item answers like a missing one.</summary>
    [Fact]
    public async Task Queries_LibraryWithoutAccess_ShowNothing()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        var library = await SeedVideoLibraryAsync();
        var item = await SeedAsync(library, ItemKind.Movie, "Hidden");
        var profile = guest.Profiles[0].Id;

        // Act
        var views = await queries.ListViewsAsync(profile, Cancel);
        var inLibrary = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = library.Id, Recursive = true }, Cancel);
        var everywhere = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, Recursive = true }, Cancel);
        var byId = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, Ids = [item.Id] }, Cancel);
        var single = await queries.GetAsync(item.Id, profile, Cancel);

        // Assert
        views.Should().BeEmpty();
        (inLibrary.Items, inLibrary.TotalCount).Should().BeEquivalentTo((Array.Empty<BrowseItem>(), 0));
        everywhere.TotalCount.Should().Be(0);
        byId.Items.Should().BeEmpty();
        single.Should().BeNull();
    }

    /// <summary>Verifies the direct children of a library, the contents of an item, and the recursive listing with the kind filter.</summary>
    [Fact]
    public async Task QueryAsync_SeriesTree_ListsByParentRecursionAndKind()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var film = await SeedAsync(library, ItemKind.Movie, "Film");
        var series = await SeedAsync(library, ItemKind.Series, "Series");
        var season1 = await SeedAsync(library, ItemKind.Season, "Season 1", series.Id, 1);
        var season2 = await SeedAsync(library, ItemKind.Season, "Season 2", series.Id, 2);
        await SeedAsync(library, ItemKind.Episode, "S2E1", season2.Id, 1);
        await SeedAsync(library, ItemKind.Episode, "S1E2", season1.Id, 2);
        await SeedAsync(library, ItemKind.Episode, "S1E1", season1.Id, 1);

        // Act
        var top = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = library.Id }, Cancel);
        var seasons = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = series.Id, Sort = [new(BrowseSortField.IndexNumber)] }, Cancel);
        var episodes = await queries.QueryAsync(
            new BrowseQuery
            {
                ProfileId = profile,
                ParentId = series.Id,
                Recursive = true,
                Kinds = [ItemKind.Episode],
                Sort = [new(BrowseSortField.ParentIndexNumber), new(BrowseSortField.IndexNumber)],
            },
            Cancel);
        var inSeasonTwo = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = series.Id, Recursive = true, ParentIndexNumber = 2 }, Cancel);
        var allInLibrary = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = library.Id, Recursive = true }, Cancel);
        var moviesAndSeries = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = library.Id, Recursive = true, Kinds = [ItemKind.Movie, ItemKind.Series] }, Cancel);

        // Assert
        top.Items.Select(item => item.Id).Should().BeEquivalentTo([film.Id, series.Id]);
        seasons.Items.Select(item => item.Title).Should().Equal("Season 1", "Season 2");
        episodes.Items.Select(item => item.Title).Should().Equal("S1E1", "S1E2", "S2E1");
        episodes.Items.Should().OnlyContain(item => item.SeriesId == series.Id && item.SeriesTitle == "Series");
        episodes.Items.Select(item => (item.ParentIndexNumber, item.IndexNumber)).Should().Equal((1, 1), (1, 2), (2, 1));
        episodes.Items.Select(item => item.SeasonId).Should().Equal(season1.Id, season1.Id, season2.Id);
        episodes.Items[0].SeasonTitle.Should().Be("Season 1");
        inSeasonTwo.Items.Select(item => item.Title).Should().Equal("S2E1");
        allInLibrary.TotalCount.Should().Be(7);
        moviesAndSeries.Items.Select(item => item.Title).Should().Equal("Film", "Series");
    }

    /// <summary>Verifies that a season knows its series and that child and unplayed counts follow the profile's own progress.</summary>
    [Fact]
    public async Task QueryAsync_SeriesAndSeasons_CountChildrenAndUnplayedForTheProfile()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();
        var series = await SeedAsync(library, ItemKind.Series, "Series");
        var season = await SeedAsync(library, ItemKind.Season, "Season 1", series.Id, 1);
        var first = await SeedAsync(library, ItemKind.Episode, "E1", season.Id, 1);
        await SeedAsync(library, ItemKind.Episode, "E2", season.Id, 2);
        var states = await GetAsync<IPlaybackStateRepository>();
        await states.SaveAsync(PlaybackState.Create(viewer, first.Id, 90_000, true, _added).Value, Cancel);

        // Act
        var forViewer = await queries.QueryAsync(new BrowseQuery { ProfileId = viewer, ParentId = library.Id, Recursive = true, Kinds = [ItemKind.Series, ItemKind.Season, ItemKind.Episode] }, Cancel);
        var forOther = await queries.QueryAsync(new BrowseQuery { ProfileId = other, ParentId = library.Id, Recursive = true, Kinds = [ItemKind.Series] }, Cancel);

        // Assert
        var seriesRow = forViewer.Items.Single(item => item.Id == series.Id);
        var seasonRow = forViewer.Items.Single(item => item.Id == season.Id);
        (seriesRow.ChildCount, seriesRow.UnplayedCount).Should().Be((1, 1));
        (seasonRow.ChildCount, seasonRow.UnplayedCount).Should().Be((2, 1));
        (seasonRow.SeriesId, seasonRow.SeriesTitle, seasonRow.IndexNumber).Should().Be((series.Id, "Series", 1));
        var episode = forViewer.Items.Single(item => item.Id == first.Id);
        (episode.UserPositionMs, episode.UserIsPlayed, episode.ChildCount).Should().Be((90_000, true, null));
        forOther.Items.Single().UnplayedCount.Should().Be(2);
    }

    /// <summary>Verifies rating and provider alternatives, paging after filtering, and the library boundary.</summary>
    [Fact]
    public async Task QueryAsync_RatingsAndProviderIds_MatchesPairsBeforePaging()
    {
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var library = await SeedVideoLibraryAsync();
        var hiddenLibrary = await SeedVideoLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [library.Id], Cancel);
        var r = ContentRating.Create("US", "R", 17).Value;
        var pg = ContentRating.Create("GB", "PG", 8).Value;
        var matching = await SeedAsync(library, ItemKind.Movie, "Alpha", ratings: [r],
            externalIds: ExternalIds.Create([new("tmdb", "42")]).Value);
        var otherMatch = await SeedAsync(library, ItemKind.Movie, "Beta", ratings: [pg],
            externalIds: ExternalIds.Create([new("imdb", "tt42")]).Value);
        await SeedAsync(library, ItemKind.Movie, "Decoy", ratings: [r],
            externalIds: ExternalIds.Create([new("imdb", "42")]).Value);
        await SeedAsync(library, ItemKind.Movie, "Unrated", externalIds: ExternalIds.Create([new("tmdb", "42")]).Value);
        await SeedAsync(hiddenLibrary, ItemKind.Movie, "Hidden", ratings: [r],
            externalIds: ExternalIds.Create([new("tmdb", "42")]).Value);
        var query = new BrowseQuery
        {
            ProfileId = account.Profiles[0].Id,
            OfficialRatings = ["r", "pg"],
            ProviderIds = [new("tmdb", "42"), new("imdb", "tt42")],
            Limit = 1,
        };

        var queries = await GetAsync<IItemBrowseQueries>();
        var first = await queries.QueryAsync(query, Cancel);
        var second = await queries.QueryAsync(query with { StartIndex = 1 }, Cancel);

        first.Items.Select(item => item.Id).Should().Equal(matching.Id);
        second.Items.Select(item => item.Id).Should().Equal(otherMatch.Id);
        (first.TotalCount, second.TotalCount).Should().Be((2, 2));
    }

    /// <summary>Verifies paging with a total, the title order, the sort keys, the search term, and the identifier list.</summary>
    [Fact]
    public async Task QueryAsync_PagingSortSearchAndIds_ReturnsTheSliceAndTheTotal()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var items = new List<MediaItem>();
        string[] titles = ["gamma", "Beta", "epsilon", "alpha", "Delta"];
        for (var i = 0; i < titles.Length; i++)
        {
            items.Add(await SeedAsync(library, ItemKind.Movie, titles[i], year: 2000 + i, added: _added.AddDays(i)));
        }

        var query = new BrowseQuery { ProfileId = profile, ParentId = library.Id };

        // Act
        var page = await queries.QueryAsync(query with { StartIndex = 1, Limit = 2 }, Cancel);
        var beyond = await queries.QueryAsync(query with { StartIndex = 9, Limit = 2 }, Cancel);
        var none = await queries.QueryAsync(query with { Limit = 0 }, Cancel);
        var newest = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.DateAdded, Descending: true)], Limit = 2 }, Cancel);
        var byYear = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.Year)] }, Cancel);
        var search = await queries.QueryAsync(query with { SearchTerm = "TA" }, Cancel);
        var wildcard = await queries.QueryAsync(query with { SearchTerm = "%" }, Cancel);
        var byIds = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, Ids = [items[0].Id, items[3].Id, Guid.CreateVersion7()] }, Cancel);
        var random = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.Random)] }, Cancel);

        // Assert
        page.Items.Select(item => item.Title).Should().Equal("Beta", "Delta");
        page.TotalCount.Should().Be(5);
        (beyond.Items, beyond.TotalCount).Should().BeEquivalentTo((Array.Empty<BrowseItem>(), 5));
        none.Items.Should().BeEmpty();
        newest.Items.Select(item => item.Title).Should().Equal("Delta", "alpha");
        byYear.Items.Select(item => item.Title).Should().Equal("gamma", "Beta", "epsilon", "alpha", "Delta");
        search.Items.Select(item => item.Title).Should().Equal("Beta", "Delta");
        wildcard.TotalCount.Should().Be(0);
        byIds.Items.Select(item => item.Title).Should().Equal("alpha", "gamma");
        random.TotalCount.Should().Be(5);
    }

    /// <summary>
    /// Verifies that the communityRating and duration keys order by their value in both directions, break ties by sort title,
    /// and put the items without a value last in both directions (CAPI-19).
    /// </summary>
    [Fact]
    public async Task QueryAsync_CommunityRatingAndDuration_TiesByTitleAndMissingLast()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        await SeedAsync(library, ItemKind.Movie, "beta", durationMs: 5_000, rating: 7.5);
        await SeedAsync(library, ItemKind.Movie, "alpha", durationMs: 5_000);
        await SeedAsync(library, ItemKind.Movie, "gamma");
        await SeedAsync(library, ItemKind.Movie, "delta", durationMs: 1_000, rating: 7.5);
        await SeedAsync(library, ItemKind.Movie, "epsilon", durationMs: 9_000, rating: 9.0);

        var query = new BrowseQuery { ProfileId = profile, ParentId = library.Id };

        // Act
        var ratingAsc = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.CommunityRating)] }, Cancel);
        var ratingDesc = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.CommunityRating, Descending: true)] }, Cancel);
        var durationAsc = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.Duration)] }, Cancel);
        var durationDesc = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.Duration, Descending: true)] }, Cancel);

        // Assert
        ratingAsc.Items.Select(item => item.Title).Should().Equal("beta", "delta", "epsilon", "alpha", "gamma");
        ratingDesc.Items.Select(item => item.Title).Should().Equal("epsilon", "beta", "delta", "alpha", "gamma");
        durationAsc.Items.Select(item => item.Title).Should().Equal("delta", "alpha", "beta", "epsilon", "gamma");
        durationDesc.Items.Select(item => item.Title).Should().Equal("epsilon", "alpha", "beta", "delta", "gamma");
    }

    /// <summary>Verifies the date sources, year fallback, stable ties and null ordering on both providers.</summary>
    [Fact]
    public async Task QueryAsync_ReleaseDate_UsesPremieresAndSortsUndatedLast()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var filmDetails = MediaItemDetails.Create(releaseDate: new DateOnly(2000, 9, 10)).Value;
        await SeedAsync(library, ItemKind.Movie, "Beta", year: 2000, details: filmDetails);
        await SeedAsync(library, ItemKind.Movie, "Alpha", year: 2000, details: filmDetails);
        await SeedAsync(library, ItemKind.Movie, "Year only", year: 2000);
        await SeedAsync(library, ItemKind.Movie, "Undated");
        var series = await SeedAsync(library, ItemKind.Series, "Series", details: MediaItemDetails.Create(firstAirDate: new DateOnly(2001, 1, 2)).Value);
        var season = await SeedAsync(library, ItemKind.Season, "Season", parentId: series.Id, index: 1);
        await SeedAsync(library, ItemKind.Episode, "Episode", parentId: season.Id, index: 1,
            details: MediaItemDetails.Create(episodeAirDate: new DateOnly(2001, 2, 1)).Value);
        var query = new BrowseQuery
        {
            ProfileId = profile,
            ParentId = library.Id,
            Recursive = true,
            Kinds = [ItemKind.Movie, ItemKind.Series, ItemKind.Episode],
        };

        // Act
        var ascending = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.ReleaseDate)] }, Cancel);
        var descending = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.ReleaseDate, Descending: true)] }, Cancel);

        // Assert
        ascending.Items.Select(item => item.Title).Should().Equal("Year only", "Alpha", "Beta", "Series", "Episode", "Undated");
        descending.Items.Select(item => item.Title).Should().Equal("Episode", "Series", "Alpha", "Beta", "Year only", "Undated");
    }

    /// <summary>Verifies completion counts stay per profile, survive progress writes, and sort with title ties.</summary>
    [Fact]
    public async Task QueryAsync_PlayCount_CountsEachCompletionOnceAndRespectsVisibility()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1, hasAllLibraries: false);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var visible = await SeedVideoLibraryAsync("Visible");
        var hidden = await SeedVideoLibraryAsync("Hidden");
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        var alpha = await SeedAsync(visible, ItemKind.Movie, "Alpha");
        var beta = await SeedAsync(visible, ItemKind.Movie, "Beta");
        var favorite = await SeedAsync(visible, ItemKind.Movie, "Zulu");
        var manual = await SeedAsync(visible, ItemKind.Movie, "Manual");
        var unseen = await SeedAsync(hidden, ItemKind.Movie, "Hidden");
        var later = _added.AddHours(1);

        // Act
        await Task.WhenAll(states.CompleteAsync(viewer, favorite.Id, _added, Cancel), states.CompleteAsync(viewer, favorite.Id, _added, Cancel));
        await states.SaveAsync(PlaybackState.Create(viewer, favorite.Id, 240_000, lastPlayedAt: later).Value, Cancel);
        await states.CompleteAsync(viewer, favorite.Id, later, Cancel);
        await states.CompleteAsync(viewer, alpha.Id, _added, Cancel);
        await states.CompleteAsync(viewer, beta.Id, _added, Cancel);
        await states.CompleteAsync(viewer, unseen.Id, _added, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, manual.Id, isPlayed: true, lastPlayedAt: _added).Value, Cancel);
        await states.CompleteAsync(other, manual.Id, _added, Cancel);
        var query = new BrowseQuery { ProfileId = viewer, Kinds = [ItemKind.Movie] };
        var ascending = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.PlayCount)] }, Cancel);
        var descending = await queries.QueryAsync(query with { Sort = [new(BrowseSortField.PlayCount, Descending: true)] }, Cancel);
        var otherProfile = await queries.QueryAsync(query with { ProfileId = other, Sort = [new(BrowseSortField.PlayCount, Descending: true)] }, Cancel);
        var finished = await states.GetAsync(viewer, favorite.Id, Cancel);

        // Assert
        ascending.Items.Select(item => (item.Title, item.UserPlayCount)).Should().Equal(("Manual", 0), ("Alpha", 1), ("Beta", 1), ("Zulu", 2));
        descending.Items.Select(item => item.Title).Should().Equal("Zulu", "Alpha", "Beta", "Manual");
        otherProfile.Items.Select(item => (item.Title, item.UserPlayCount)).Should().Equal(("Manual", 1), ("Alpha", 0), ("Beta", 0), ("Zulu", 0));
        finished.Should().BeEquivalentTo(PlaybackState.Create(viewer, favorite.Id, isPlayed: true, lastPlayedAt: later).Value);
    }

    /// <summary>Verifies a 300-item slice uses the same item query and skips the standalone total-count command.</summary>
    [Fact]
    public async Task QueryAsync_CountDisabled_ReturnsTheSameVisiblePageWithOneCommand()
    {
        // Arrange
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var visible = await SeedVideoLibraryAsync("Paged movies");
        var hidden = await SeedVideoLibraryAsync("Hidden movies");
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        for (var index = 0; index < 305; index++)
        {
            await SeedAsync(visible, ItemKind.Movie, $"Page {index:D3}");
        }

        await SeedAsync(hidden, ItemKind.Movie, "Hidden");
        var factory = await GetAsync<IDbConnectionFactory>();
        var countedLog = new RecordingDbConnectionFactory(factory);
        var uncountedLog = new RecordingDbConnectionFactory(factory);
        var query = new BrowseQuery
        {
            ProfileId = profile, Recursive = true, StartIndex = 2, Limit = 300, IncludeFolderTags = false,
        };

        // Act
        var counted = await CreateQueries(countedLog).QueryAsync(query, Cancel);
        var uncounted = await CreateQueries(uncountedLog).QueryAsync(query with { IncludeTotalCount = false }, Cancel);

        // Assert
        counted.TotalCount.Should().Be(305);
        uncounted.TotalCount.Should().Be(0);
        uncounted.Items.Should().HaveCount(300);
        uncounted.Items.Select(item => item.Id).Should().Equal(counted.Items.Select(item => item.Id));
        countedLog.Statements.Should().HaveCount(2);
        countedLog.Statements[0].Should().StartWith("SELECT count(*) FROM media_items");
        uncountedLog.Statements.Should().ContainSingle().Which.Should().Be(countedLog.Statements[1]);
    }

    /// <summary>Verifies that a single item carries its streams, container, certification, and the profile's progress.</summary>
    [Fact]
    public async Task GetAsync_MovieWithStreamsAndRating_ReturnsTheDetail()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(ratingCountry: "DE");
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id, withRating: true, title: "Film");
        var items = await GetAsync<IMediaItemRepository>();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        await items.ReplaceStreamsAsync(
            item.Id,
            [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080).Value, MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2).Value],
            Cancel);
        await (await GetAsync<IPlaybackStateRepository>()).SaveAsync(PlaybackState.Create(profile, item.Id, 1_234, false, _added).Value, Cancel);

        // Act
        var detail = await queries.GetAsync(item.Id, profile, Cancel);
        var missing = await queries.GetAsync(Guid.CreateVersion7(), profile, Cancel);

        // Assert
        missing.Should().BeNull();
        detail.Should().NotBeNull();
        detail!.Title.Should().Be("Film");
        detail.Container.Should().Be("mkv");
        detail.Certification.Should().Be(item.Ratings[0].Certification);
        detail.Streams.Select(stream => stream.Codec).Should().Equal("h264", "aac");
        (detail.UserPositionMs, detail.UserIsPlayed).Should().Be((1_234, false));
        detail.ExternalIds.Should().BeEmpty();
    }

    /// <summary>Verifies item-browse details select the server's configured rating country before US.</summary>
    [Fact]
    public async Task GetAsync_ItemWithServerDefaultRatingCountry_ShowsTheServerCertification()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(ratingCountry: "FR");
        var library = await SeedVideoLibraryAsync();
        var item = MediaItem.Create(
            Guid.CreateVersion7(),
            library.Id,
            ItemKind.Movie,
            "A film",
            _added,
            ratings: [
                ContentRating.Create("US", "PG-13", 13).Value,
                ContentRating.Create("DE", "FSK 12", 12).Value,
            ]).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        var settings = await GetAsync<Stratos.Core.Server.IServerSettingStore>();
        await settings.SetAsync(new Stratos.Core.Server.ServerSetting("ratings.country", "\"DE\""), _added, Cancel);

        // Act
        var detail = await queries.GetAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail!.Certification.Should().Be("FSK 12");
    }

    /// <summary>
    /// Verifies the title search (VID-05.3): a part of a title in any case and with accents, a two-character term, a term with
    /// quotes and wildcards (matched literally), and that a renamed or deleted item is found by its current title only.
    /// </summary>
    [Fact]
    public async Task QueryAsync_SearchTerm_FindsPartsOfCurrentTitlesOnly()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var wizard = await SeedAsync(library, ItemKind.Movie, "Čarobnjak iz Oza");
        var quoted = await SeedAsync(library, ItemKind.Movie, "The \"Matrix\" 100% (Reloaded)");
        var renamed = await SeedAsync(library, ItemKind.Movie, "Old Name");
        var removed = await SeedAsync(library, ItemKind.Movie, "Vanishing Act");
        var query = new BrowseQuery { ProfileId = profile, Recursive = true };
        (await repository.UpdateAsync(MediaItem.Create(renamed.Id, library.Id, ItemKind.Movie, "Brand New", renamed.DateAdded, year: null).Value, Cancel)).IsSuccess.Should().BeTrue();
        (await repository.DeleteAsync(removed.Id, Cancel)).Should().BeTrue();

        // Act
        async Task<string[]> Find(string term) =>
            [.. (await queries.QueryAsync(query with { SearchTerm = term }, Cancel)).Items.Select(item => item.Title)];
        var accents = await Find("ČAROB");
        var middle = await Find("jak iz");
        var twoCharacters = await Find("oz");
        var quotes = await Find("\"matrix\"");
        var percent = await Find("100% (re");
        var oldName = await Find("Old Name");
        var newName = await Find("brand n");
        var gone = await Find("Vanishing");
        var injection = await Find("a\" OR \"b");

        // Assert
        accents.Should().Equal("Čarobnjak iz Oza");
        middle.Should().Equal("Čarobnjak iz Oza");
        twoCharacters.Should().Equal("Čarobnjak iz Oza");
        quotes.Should().Equal(quoted.Title);
        percent.Should().Equal(quoted.Title);
        oldName.Should().BeEmpty();
        newName.Should().Equal("Brand New");
        gone.Should().BeEmpty();
        injection.Should().BeEmpty();
        wizard.Id.Should().NotBe(Guid.Empty);
    }

    /// <summary>Verifies that a search never returns an item of a library the profile may not see.</summary>
    [Fact]
    public async Task QueryAsync_SearchInLibraryWithoutAccess_FindsNothing()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        var owner = await SeedAccountAsync();
        var library = await SeedVideoLibraryAsync();
        await SeedAsync(library, ItemKind.Movie, "Secret Film");

        // Act
        var forGuest = await queries.QueryAsync(new BrowseQuery { ProfileId = guest.Profiles[0].Id, Recursive = true, SearchTerm = "secret" }, Cancel);
        var forOwner = await queries.QueryAsync(new BrowseQuery { ProfileId = owner.Profiles[0].Id, Recursive = true, SearchTerm = "secret" }, Cancel);

        // Assert
        forGuest.TotalCount.Should().Be(0);
        forOwner.TotalCount.Should().Be(1);
    }

    /// <summary>
    /// Verifies "hide from Continue watching" (CAPI-13): a hidden item leaves the resumable list but keeps its position, hiding is per
    /// profile, new progress brings the item back, and showing it again clears the hide.
    /// </summary>
    [Fact]
    public async Task QueryAsync_Resumable_HiddenItemLeavesUntilPlayedAgain()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();
        var film = await SeedAsync(library, ItemKind.Movie, "Film");
        var kept = await SeedAsync(library, ItemKind.Movie, "Kept");
        await states.SaveAsync(PlaybackState.Create(viewer, film.Id, 600_000, false, _added.AddHours(1)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, kept.Id, 300_000, false, _added.AddHours(1)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(other, film.Id, 100_000, false, _added.AddHours(1)).Value, Cancel);
        async Task<string[]> ResumableAsync(Guid profile) =>
            [.. (await queries.QueryAsync(new BrowseQuery { ProfileId = profile, ParentId = library.Id, Recursive = true, Resumable = true, Sort = [new(BrowseSortField.Title)] }, Cancel)).Items.Select(item => item.Title)];

        // Act
        await states.SetHiddenAsync(viewer, film.Id, _added.AddHours(2), Cancel);
        var hidden = await ResumableAsync(viewer);
        var forOther = await ResumableAsync(other);
        var position = (await queries.GetAsync(film.Id, viewer, Cancel))!.UserPositionMs;
        await states.SaveAsync(PlaybackState.Create(viewer, film.Id, 700_000, false, _added.AddHours(3)).Value, Cancel);
        var playedAgain = await ResumableAsync(viewer);
        await states.SetHiddenAsync(viewer, kept.Id, _added.AddHours(4), Cancel);
        await states.SetHiddenAsync(viewer, kept.Id, null, Cancel);
        var shown = await ResumableAsync(viewer);

        // Assert
        hidden.Should().Equal("Kept");
        forOther.Should().Equal("Film");
        position.Should().Be(600_000);
        playedAgain.Should().Equal("Film", "Kept");
        shown.Should().Equal("Film", "Kept");
    }

    /// <summary>Verifies that the profile's star rating (<c>profile_ratings</c>) reaches the browse item in half stars, only for that profile, and goes away when removed (CAPI-13).</summary>
    [Fact]
    public async Task GetAsync_ProfileRating_ShowsOnTheItemOfThatProfileOnly()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var ratings = await GetAsync<IProfileRatingRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (profile, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();
        var film = await SeedAsync(library, ItemKind.Movie, "Film");

        // Act
        await ratings.SetAsync(profile, film.Id, 7, _added, Cancel);
        var rated = (await queries.GetAsync(film.Id, profile, Cancel))!;
        var forOther = (await queries.GetAsync(film.Id, other, Cancel))!;
        await ratings.RemoveAsync(profile, film.Id, Cancel);
        var cleared = (await queries.GetAsync(film.Id, profile, Cancel))!;

        // Assert
        rated.UserRatingHalves.Should().Be(7);
        forOther.UserRatingHalves.Should().BeNull();
        cleared.UserRatingHalves.Should().BeNull();
    }

    /// <summary>Verifies the filters of "Continue watching" and of played and unplayed, and that the total follows them (PROG-02).</summary>
    [Fact]
    public async Task QueryAsync_ResumableAndPlayedFilters_FollowTheProfilesProgress()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();
        var started = await SeedAsync(library, ItemKind.Movie, "Started");
        var older = await SeedAsync(library, ItemKind.Movie, "Started earlier");
        var finished = await SeedAsync(library, ItemKind.Movie, "Finished");
        await SeedAsync(library, ItemKind.Movie, "Untouched");
        await states.SaveAsync(PlaybackState.Create(viewer, started.Id, 600_000, false, _added.AddHours(5)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, older.Id, 300_000, false, _added.AddHours(2)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, finished.Id, 0, true, _added.AddHours(3)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(other, finished.Id, 100_000, false, _added.AddHours(4)).Value, Cancel);
        BrowseQuery Ask(Guid profile, bool resumable = false, bool? played = null) =>
            new() { ProfileId = profile, ParentId = library.Id, Recursive = true, Resumable = resumable, Played = played, Sort = [new(BrowseSortField.LastPlayed, Descending: true)] };

        // Act
        var resumable = await queries.QueryAsync(Ask(viewer, resumable: true), Cancel);
        var played = await queries.QueryAsync(Ask(viewer, played: true), Cancel);
        var notPlayed = await queries.QueryAsync(Ask(viewer, played: false), Cancel);
        var forOther = await queries.QueryAsync(Ask(other, resumable: true), Cancel);

        // Assert
        resumable.Items.Select(item => item.Title).Should().Equal("Started", "Started earlier");
        resumable.TotalCount.Should().Be(2);
        played.Items.Select(item => item.Title).Should().Equal("Finished");
        played.TotalCount.Should().Be(1);
        notPlayed.Items.Select(item => item.Title).Should().BeEquivalentTo("Started", "Started earlier", "Untouched");
        notPlayed.TotalCount.Should().Be(3);
        forOther.Items.Select(item => item.Title).Should().Equal("Finished");
    }

    /// <summary>
    /// Verifies "Next up": the first unplayed regular episode after the last one played, per series, newest activity first;
    /// a series not started, finished, or whose next episode is already started is left out; specials never count.
    /// </summary>
    [Fact]
    public async Task ListNextUpAsync_SeveralSeries_ReturnsOneNextEpisodeEach()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();

        async Task<(Guid Series, Guid[] Episodes)> SeriesAsync(string name, params (int Season, int Episode)[] episodes)
        {
            var series = await SeedAsync(library, ItemKind.Series, name);
            var seasons = new Dictionary<int, MediaItem>();
            var ids = new List<Guid>();
            foreach (var (season, episode) in episodes)
            {
                if (!seasons.TryGetValue(season, out var parent))
                {
                    parent = await SeedAsync(library, ItemKind.Season, $"{name} season {season}", series.Id, season);
                    seasons[season] = parent;
                }

                ids.Add((await SeedAsync(library, ItemKind.Episode, $"{name} S{season}E{episode}", parent.Id, episode)).Id);
            }

            return (series.Id, [.. ids]);
        }

        Task Played(Guid episode, int hours) => states.SaveAsync(PlaybackState.Create(viewer, episode, 0, true, _added.AddHours(hours)).Value, Cancel);

        // A: special, S1E1..E3, S2E1; E1 and E2 played, so E3 is next (the special S0E1 is never suggested).
        var a = await SeriesAsync("A", (0, 1), (1, 1), (1, 2), (1, 3), (2, 1));
        await Played(a.Episodes[1], 1);
        await Played(a.Episodes[2], 3);

        // B: E1 played, E2 already started: it is in "Continue watching", not here.
        var b = await SeriesAsync("B", (1, 1), (1, 2));
        await Played(b.Episodes[0], 2);
        await states.SaveAsync(PlaybackState.Create(viewer, b.Episodes[1], 300_000, false, _added.AddHours(6)).Value, Cancel);

        // C: nothing played. D: everything played. E: E1 played last of all, so E2 comes first.
        await SeriesAsync("C", (1, 1), (1, 2));
        var d = await SeriesAsync("D", (1, 1));
        await Played(d.Episodes[0], 2);
        var e = await SeriesAsync("E", (1, 1), (1, 2));
        await Played(e.Episodes[0], 4);

        // Act
        var next = await queries.ListNextUpAsync(viewer, 10, Cancel);
        var limited = await queries.ListNextUpAsync(viewer, 1, Cancel);
        var forOther = await queries.ListNextUpAsync(other, 10, Cancel);

        // Assert
        next.Select(item => item.Title).Should().Equal("E S1E2", "A S1E3");
        next.Should().OnlyContain(item => item.Kind == ItemKind.Episode && item.SeriesId != null);
        limited.Select(item => item.Title).Should().Equal("E S1E2");
        forOther.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies "next up" for one series (CAPI-04): the first regular episode when nothing was played, the one after the last
    /// played in the middle, nothing when all is played, a started next episode with its user data, specials skipped, and
    /// nothing for a profile that may not see the library.
    /// </summary>
    [Fact]
    public async Task GetNextUpForSeriesAsync_ProgressOfAProfile_AnswersTheEpisodeToPlay()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync();
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        var viewer = account.Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var series = await SeedAsync(library, ItemKind.Series, "Show");
        var special = await SeedAsync(library, ItemKind.Season, "Specials", series.Id, 0);
        var season = await SeedAsync(library, ItemKind.Season, "Season 1", series.Id, 1);
        var season2 = await SeedAsync(library, ItemKind.Season, "Season 2", series.Id, 2);
        await SeedAsync(library, ItemKind.Episode, "Special", special.Id, 1);
        var e1 = await SeedAsync(library, ItemKind.Episode, "S1E1", season.Id, 1);
        var e2 = await SeedAsync(library, ItemKind.Episode, "S1E2", season.Id, 2);
        var e3 = await SeedAsync(library, ItemKind.Episode, "S2E1", season2.Id, 1);

        // Act
        var notStarted = await queries.GetNextUpForSeriesAsync(viewer, series.Id, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, e1.Id, 0, true, _added.AddHours(1)).Value, Cancel);
        var middle = await queries.GetNextUpForSeriesAsync(viewer, series.Id, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, e2.Id, 300_000, false, _added.AddHours(2)).Value, Cancel);
        var started = await queries.GetNextUpForSeriesAsync(viewer, series.Id, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, e2.Id, 0, true, _added.AddHours(3)).Value, Cancel);
        var last = await queries.GetNextUpForSeriesAsync(viewer, series.Id, Cancel);
        await states.SaveAsync(PlaybackState.Create(viewer, e3.Id, 0, true, _added.AddHours(4)).Value, Cancel);
        var allPlayed = await queries.GetNextUpForSeriesAsync(viewer, series.Id, Cancel);
        var hidden = await queries.GetNextUpForSeriesAsync(guest.Profiles[0].Id, series.Id, Cancel);

        // Assert
        notStarted!.Title.Should().Be("S1E1");
        middle!.Title.Should().Be("S1E2");
        started!.Title.Should().Be("S1E2");
        started.UserPositionMs.Should().Be(300_000);
        last!.Title.Should().Be("S2E1");
        allPlayed.Should().BeNull();
        hidden.Should().BeNull();
    }

    /// <summary>Verifies the CAPI-05 filters alone and combined: played state, genres (any case, OR), year range, the profile's list, with other profiles' data and hidden libraries left out.</summary>
    [Fact]
    public async Task QueryAsync_PlayedGenreYearAndListFilters_ReturnOnlyMatchingItems()
    {
        // Arrange
        var queries = await GetAsync<IItemBrowseQueries>();
        var texts = await GetAsync<IItemTextStore>();
        var account = await SeedAccountAsync(extraProfiles: 1, hasAllLibraries: false);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedVideoLibraryAsync();
        var hiddenLibrary = await SeedVideoLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [library.Id], Cancel);
        var heat = await SeedAsync(library, ItemKind.Movie, "Heat", year: 1995);
        var alien = await SeedAsync(library, ItemKind.Movie, "Alien", year: 1979);
        var up = await SeedAsync(library, ItemKind.Movie, "Up", year: 2009);
        var undated = await SeedAsync(library, ItemKind.Movie, "Undated");
        var secret = await SeedAsync(hiddenLibrary, ItemKind.Movie, "Forbidden Zed", year: 1995);
        await texts.SetAsync(new ItemTexts(heat.Id, null, null, null, null, ["Crime", "Drama"], "t", _added), Cancel);
        await texts.SetAsync(new ItemTexts(alien.Id, null, null, null, null, ["Horror", "Sci-Fi"], "t", _added), Cancel);
        await texts.SetAsync(new ItemTexts(up.Id, null, null, null, null, ["Animation"], "t", _added), Cancel);
        await texts.SetAsync(new ItemTexts(secret.Id, null, null, null, null, ["Crime"], "t", _added), Cancel);
        await (await GetAsync<IPlaybackStateRepository>()).SaveAsync(PlaybackState.Create(viewer, heat.Id, 90_000, true, _added).Value, Cancel);
        await (await GetAsync<IPlaybackStateRepository>()).SaveAsync(PlaybackState.Create(other, alien.Id, 90_000, true, _added).Value, Cancel);
        var watchlist = await GetAsync<IWatchlistStore>();
        await watchlist.AddAsync(viewer, alien.Id, _added, Cancel);
        await watchlist.AddAsync(other, up.Id, _added, Cancel);

        async Task<string[]> TitlesAsync(BrowseQuery query) =>
            [.. (await queries.QueryAsync(query with { ProfileId = viewer, Recursive = true, Sort = [new BrowseSort(BrowseSortField.Title)] }, Cancel)).Items.Select(item => item.Title)];
        var plain = new BrowseQuery { ProfileId = viewer };

        // Act and assert
        (await TitlesAsync(plain with { Played = true })).Should().Equal("Heat");
        (await TitlesAsync(plain with { Played = false })).Should().Equal("Alien", "Undated", "Up");
        (await TitlesAsync(plain with { Genres = ["horror", "CRIME"] })).Should().Equal("Alien", "Heat");
        (await TitlesAsync(plain with { Genres = ["Western"] })).Should().BeEmpty();
        (await TitlesAsync(plain with { YearFrom = 1995, YearTo = 1995 })).Should().Equal("Heat");
        (await TitlesAsync(plain with { YearFrom = 1990 })).Should().Equal("Heat", "Up");
        (await TitlesAsync(plain with { YearTo = 1990 })).Should().Equal("Alien");
        (await TitlesAsync(plain with { InWatchlist = true })).Should().Equal("Alien");
        (await TitlesAsync(plain with { InWatchlist = false })).Should().Equal("Heat", "Undated", "Up");
        (await TitlesAsync(plain with { Genres = ["crime", "horror"], Played = false, YearTo = 1990, InWatchlist = true })).Should().Equal("Alien");
        (await TitlesAsync(plain with { Genres = ["Crime"], ParentId = hiddenLibrary.Id })).Should().BeEmpty();
        (await queries.QueryAsync(plain with { Genres = ["Horror"], Recursive = true }, Cancel)).TotalCount.Should().Be(1);
    }

    /// <summary>Verifies that folded names, letter counts, bounds, and paging agree on every provider.</summary>
    [Fact]
    public async Task NamesAndLetters_UseTheSameFoldedSortTitleAndVisibility()
    {
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var library = await SeedVideoLibraryAsync();
        var hidden = await SeedVideoLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [library.Id], Cancel);

        await SeedAsync(library, ItemKind.Movie, "Æon Flux");
        await SeedAsync(library, ItemKind.Movie, "A");
        await SeedAsync(library, ItemKind.Movie, "Z displayed", sortTitle: "A_cut");
        await SeedAsync(library, ItemKind.Movie, "Đurđica");
        await SeedAsync(library, ItemKind.Movie, "Élite");
        await SeedAsync(library, ItemKind.Movie, "E\u0301cho");
        await SeedAsync(library, ItemKind.Movie, "12 Monkeys");
        await SeedAsync(library, ItemKind.Movie, "!Bang");
        await SeedAsync(library, ItemKind.Movie, "東京");
        var series = await SeedAsync(library, ItemKind.Series, "Border");
        await SeedAsync(library, ItemKind.Season, "Season", parentId: series.Id, index: 1);
        await SeedAsync(hidden, ItemKind.Movie, "Élite hidden");

        var all = await queries.ListLettersAsync(profile, library.Id, [], Cancel);
        all.Should().Equal(("#", 3), ("A", 3), ("B", 1), ("D", 1), ("E", 2));
        var movieLetters = await queries.ListLettersAsync(profile, library.Id, [ItemKind.Movie], Cancel);
        movieLetters.Should().Equal(("#", 3), ("A", 3), ("D", 1), ("E", 2));
        (await queries.ListLettersAsync(profile, hidden.Id, [], Cancel)).Should().BeEmpty();

        var movies = new BrowseQuery { ParentId = library.Id, ProfileId = profile, Kinds = [ItemKind.Movie] };
        foreach (var (letter, count) in movieLetters)
        {
            var page = await queries.QueryAsync(movies with { NameFilter = new BrowseNameFilter(letter, null), Limit = 1 }, Cancel);
            page.TotalCount.Should().Be(count, letter);
            page.Items.Should().ContainSingle();
        }

        var numbers = await queries.QueryAsync(movies with { NameFilter = new BrowseNameFilter(null, "A") }, Cancel);
        numbers.Items.Select(item => item.Title).Should().BeEquivalentTo("12 Monkeys", "!Bang", "東京");
        var startAtE = await queries.QueryAsync(movies with { NameFilter = new BrowseNameFilter(null, null, "é") }, Cancel);
        startAtE.Items.Select(item => item.Title).Should().BeEquivalentTo("Élite", "E\u0301cho");
        var range = await queries.QueryAsync(movies with { NameFilter = new BrowseNameFilter("a", "ae") }, Cancel);
        range.Items.Should().ContainSingle().Which.Title.Should().Be("A");
        var literal = await queries.QueryAsync(movies with { NameFilter = new BrowseNameFilter("a_", null) }, Cancel);
        literal.Items.Should().ContainSingle().Which.Title.Should().Be("Z displayed");
        var visibleOnly = await queries.QueryAsync(movies with { ParentId = null, NameFilter = new BrowseNameFilter("e", null) }, Cancel);
        visibleOnly.TotalCount.Should().Be(2);
    }

    /// <summary>Verifies ancestry order for video and music, including the visible library and the empty chain at its root.</summary>
    [Fact]
    public async Task Ancestors_VisibleTargets_ReturnOrderedParentsAndLibrary()
    {
        var queries = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var video = await SeedLibraryAsync(name: "Shows", content: LibraryContent.Series);
        var films = await SeedVideoLibraryAsync("Films");
        var music = TestDataFactory.CreateLibrary(mediaType: MediaType.Music);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(music, Cancel)).IsSuccess.Should().BeTrue();
        var show = await SeedAsync(video, ItemKind.Series, "Show");
        var season = await SeedAsync(video, ItemKind.Season, "Season 1", show.Id, 1);
        var episode = await SeedAsync(video, ItemKind.Episode, "Episode 1", season.Id, 1);
        var film = await SeedAsync(films, ItemKind.Movie, "Film");
        var album = await SeedAsync(music, ItemKind.Album, "Album");
        var track = await SeedAsync(music, ItemKind.Track, "Track", album.Id);

        foreach (var (target, library, parents) in new (MediaItem, Library, Guid[])[]
        {
            (episode, video, [season.Id, show.Id]), (season, video, [show.Id]), (film, films, []), (track, music, [album.Id]),
        })
        {
            var chain = await ItemAncestorsQuery.GetAsync(queries, target.Id, profile, Cancel);
            chain.Should().NotBeNull();
            chain?.Parents.Select(item => item.Id).Should().Equal(parents);
            chain?.Library.Should().BeEquivalentTo(new { library.Id, library.Name, library.MediaType });
        }

        var root = await ItemAncestorsQuery.GetAsync(queries, music.Id, profile, Cancel);
        root.Should().BeEquivalentTo(new ItemAncestors([], null));
    }

    /// <summary>Verifies that invisible targets and libraries are missing while a granted library is named.</summary>
    [Fact]
    public async Task Ancestors_LimitedProfile_HidesUnlistedLibrariesAndItems()
    {
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var visible = await SeedVideoLibraryAsync();
        var hidden = await SeedVideoLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        var privateFilm = await SeedAsync(hidden, ItemKind.Movie, "Hidden film");
        var publicFilm = await SeedAsync(visible, ItemKind.Movie, "Visible film");

        (await ItemAncestorsQuery.GetAsync(queries, privateFilm.Id, profile, Cancel)).Should().BeNull();
        (await ItemAncestorsQuery.GetAsync(queries, hidden.Id, profile, Cancel)).Should().BeNull();
        (await ItemAncestorsQuery.GetAsync(queries, Guid.CreateVersion7(), profile, Cancel)).Should().BeNull();
        var chain = await ItemAncestorsQuery.GetAsync(queries, publicFilm.Id, profile, Cancel);
        chain.Should().BeEquivalentTo(new { Parents = Array.Empty<BrowseItem>(), Library = new { visible.Id, visible.Name } });
    }

    private async Task<Library> SeedVideoLibraryAsync(string? name = null) => await SeedLibraryAsync(name: name);

    private async Task<MediaItem> SeedAsync(
        Library library,
        ItemKind kind,
        string title,
        Guid? parentId = null,
        int? index = null,
        int? year = null,
        DateTimeOffset? added = null,
        long? durationMs = null,
        double? rating = null,
        MediaItemDetails? details = null,
        string? sortTitle = null,
        ExternalIds? externalIds = null,
        IReadOnlyList<ContentRating>? ratings = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, kind, title, added ?? _added, parentId, sortTitle: sortTitle, year: year, indexNumber: index, details: details, externalIds: externalIds, ratings: ratings).Value;
        if (durationMs is { } duration)
        {
            item = item.WithDuration(duration).Value;
        }

        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        if (rating is { } communityRating)
        {
            await (await GetAsync<IItemTextStore>()).SetAsync(new ItemTexts(item.Id, null, null, null, communityRating, [], "test", _added), Cancel);
        }

        return item;
    }
}
