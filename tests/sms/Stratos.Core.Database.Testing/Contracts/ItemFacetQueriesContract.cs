// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IItemFacetQueries"/> must have on every database provider (CAPI-16): the genre list counts the items
/// the profile may see, sorted by name, and the facets of a page of items come back in batch. Each provider's test project derives
/// one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemFacetQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _fetched = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that genres are counted per item, sorted by name, filtered by library and kind, and that a genre of a hidden library is not listed.</summary>
    [Fact]
    public async Task ListGenresAsync_VisibleAndHiddenItems_CountsOnlyWhatTheProfileMaySee()
    {
        // Arrange
        var texts = await GetAsync<IItemTextStore>();
        var queries = await GetAsync<IItemFacetQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var visible = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        var first = await SeedItemAsync(visible.Id, rootId: visible.Roots[0].Id);
        var second = await SeedItemAsync(visible.Id, rootId: visible.Roots[0].Id);
        var secret = await SeedItemAsync(hidden.Id, rootId: hidden.Roots[0].Id);
        await texts.SetAsync(new ItemTexts(first.Id, null, null, null, null, ["Drama", "Action"], "tmdb", _fetched), Cancel);
        await texts.SetAsync(new ItemTexts(second.Id, null, null, null, null, ["Drama", "Comedy"], "tmdb", _fetched), Cancel);
        await texts.SetAsync(new ItemTexts(secret.Id, null, null, null, null, ["Drama", "Horror"], "tmdb", _fetched), Cancel);
        var profile = account.Profiles[0].Id;

        // Act
        var all = await queries.ListGenresAsync(profile, null, [], Cancel);
        var inLibrary = await queries.ListGenresAsync(profile, visible.Id, [ItemKind.Movie], Cancel);
        var series = await queries.ListGenresAsync(profile, null, [ItemKind.Series], Cancel);

        // Assert
        all.Should().Equal(new GenreCount("Action", 1), new GenreCount("Comedy", 1), new GenreCount("Drama", 2));
        inLibrary.Should().Equal(all);
        series.Should().BeEmpty();
    }

    /// <summary>Verifies deduplicated visible studio counts, filters, paging and OR browse on both providers.</summary>
    [Fact]
    public async Task ListStudiosAsync_VisibleTitles_CountsDistinctItemsAndFiltersBrowse()
    {
        var facets = await GetAsync<IItemFacetQueries>();
        var browse = await GetAsync<IItemBrowseQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var visible = await SeedLibraryAsync();
        var shows = await SeedLibraryAsync(content: Stratos.Sdk.Libraries.LibraryContent.Series);
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id, shows.Id], Cancel);

        var first = await AddTitleAsync(visible.Id, ItemKind.Movie, "First", "Atlas", "Bowery");
        await AddTitleAsync(visible.Id, ItemKind.Movie, "Second", "atlas");
        var series = await AddTitleAsync(shows.Id, ItemKind.Series, "Series", "Zenith");
        await AddTitleAsync(hidden.Id, ItemKind.Movie, "Hidden", "Atlas", "Secret");
        var profile = account.Profiles[0].Id;
        var query = new StudioBrowseQuery { ProfileId = profile };

        var all = await facets.ListStudiosAsync(query, Cancel);
        var page = await facets.ListStudiosAsync(query with { StartIndex = 1, Limit = 1 }, Cancel);
        var pastEnd = await facets.ListStudiosAsync(query with { StartIndex = 20, Limit = 1 }, Cancel);
        var library = await facets.ListStudiosAsync(query with { ParentId = visible.Id }, Cancel);
        var selectedKind = await facets.ListStudiosAsync(query with { Kinds = [ItemKind.Series] }, Cancel);
        var search = await facets.ListStudiosAsync(query with { SearchTerm = " BOW ", IncludeTotalCount = false }, Cancel);
        var invisible = await facets.ListStudiosAsync(query with { ParentId = hidden.Id }, Cancel);
        var filtered = await browse.QueryAsync(
            new BrowseQuery { ProfileId = profile, Recursive = true, Studios = [" bowery ", "zenith", "Secret"] }, Cancel);

        all.Items.Should().Equal(new StudioCount("Atlas", 2), new StudioCount("Bowery", 1), new StudioCount("Zenith", 1));
        all.TotalCount.Should().Be(3);
        page.Items.Should().Equal(new StudioCount("Bowery", 1));
        page.TotalCount.Should().Be(3);
        pastEnd.Items.Should().BeEmpty();
        pastEnd.TotalCount.Should().Be(3);
        library.Items.Should().Equal(new StudioCount("Atlas", 2), new StudioCount("Bowery", 1));
        selectedKind.Items.Should().Equal(new StudioCount("Zenith", 1));
        search.Items.Should().Equal(new StudioCount("Bowery", 1));
        search.TotalCount.Should().Be(0);
        invisible.Items.Should().BeEmpty();
        filtered.Items.Select(item => item.Id).Should().Equal(first.Id, series.Id);
        filtered.TotalCount.Should().Be(2);

        async Task<MediaItem> AddTitleAsync(Guid libraryId, ItemKind kind, string title, params string[] studios)
        {
            var details = MediaItemDetails.Create(studios: studios, networks: ["Network Only"]).Value;
            var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _fetched, details: details).Value;
            (await repository.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            return item;
        }
    }

    /// <summary>Verifies the filter sheet values: genres with counts, years newest first, certifications, below a library or an item, and nothing of a hidden library.</summary>
    [Fact]
    public async Task ListFiltersAsync_BelowParent_ReturnsGenresYearsAndRatingsOfVisibleItems()
    {
        // Arrange
        var texts = await GetAsync<IItemTextStore>();
        var queries = await GetAsync<IItemFacetQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var library = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [library.Id], Cancel);
        var older = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Old", _fetched, rootId: library.Roots[0].Id, path: "old.mkv", year: 1999,
            ratings: [ContentRating.Create("US", "R", 17).Value]).Value;
        var newer = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "New", _fetched, rootId: library.Roots[0].Id, path: "new.mkv", year: 2020,
            ratings: [ContentRating.Create("US", "PG", 8).Value]).Value;
        var secret = MediaItem.Create(Guid.CreateVersion7(), hidden.Id, ItemKind.Movie, "Secret", _fetched, rootId: hidden.Roots[0].Id, path: "s.mkv", year: 1980,
            ratings: [ContentRating.Create("US", "NC-17", 18).Value]).Value;
        foreach (var item in new[] { older, newer, secret })
        {
            (await repository.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        await texts.SetAsync(new ItemTexts(older.Id, null, null, null, null, ["Drama"], "t", _fetched), Cancel);
        await texts.SetAsync(new ItemTexts(newer.Id, null, null, null, null, ["Drama", "Comedy"], "t", _fetched), Cancel);
        await texts.SetAsync(new ItemTexts(secret.Id, null, null, null, null, ["Horror"], "t", _fetched), Cancel);
        var profile = account.Profiles[0].Id;

        // Act
        var all = await queries.ListFiltersAsync(profile, null, [], Cancel);
        var below = await queries.ListFiltersAsync(profile, library.Id, [ItemKind.Movie], Cancel);
        var series = await queries.ListFiltersAsync(profile, library.Id, [ItemKind.Series], Cancel);

        // Assert
        all.Genres.Should().Equal(new GenreCount("Comedy", 1), new GenreCount("Drama", 2));
        all.Years.Should().Equal(2020, 1999);
        all.OfficialRatings.Should().Equal("PG", "R");
        below.Should().BeEquivalentTo(all);
        series.Genres.Should().BeEmpty();
        series.Years.Should().BeEmpty();
    }

    /// <summary>Verifies that a batch read returns genres in order, the first studio and the certification of the profile's country, and leaves out items with none.</summary>
    [Fact]
    public async Task GetFacetsAsync_SeveralItems_ReturnsGenresStudioAndRatingOfTheProfilesCountry()
    {
        // Arrange
        var texts = await GetAsync<IItemTextStore>();
        var queries = await GetAsync<IItemFacetQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync(ratingCountry: "DE");
        var library = await SeedLibraryAsync();
        var film = MediaItem.Create(
            Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Film", _fetched, rootId: library.Roots[0].Id, path: "film.mkv",
            ratings: [ContentRating.Create("US", "PG-13", 13).Value, ContentRating.Create("DE", "FSK 12", 12).Value],
            details: MediaItemDetails.Create(studios: ["First Studio", "Second Studio"], networks: ["Net"]).Value).Value;
        (await repository.AddAsync(film, Cancel)).IsSuccess.Should().BeTrue();
        var bare = await SeedItemAsync(library.Id, rootId: library.Roots[0].Id);
        await texts.SetAsync(new ItemTexts(film.Id, null, null, null, null, ["Drama", "Action", "Comedy"], "tmdb", _fetched), Cancel);

        // Act
        var facets = await queries.GetFacetsAsync(account.Profiles[0].Id, [film.Id, bare.Id, film.Id], Cancel);
        var none = await queries.GetFacetsAsync(account.Profiles[0].Id, [], Cancel);

        // Assert
        facets.Keys.Should().Equal(film.Id);
        facets[film.Id].Genres.Should().Equal("Drama", "Action", "Comedy");
        facets[film.Id].Studio.Should().Be("First Studio");
        facets[film.Id].OfficialRating.Should().Be("FSK 12");
        none.Should().BeEmpty();
    }
}
