// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior of a library list that shows collections instead of their titles (COLL-03.1) on every database provider, and
/// of the play queue of a collection (COLL-03.2).
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class CollapsedLibraryListContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the acceptance: with the switch on, a library of five films where three are in one collection lists three
    /// entries (the collection once, the two other films), the collection as kind <c>collection</c>; with the switch off all five.
    /// </summary>
    [Fact]
    public async Task ListByLibraryAsync_CollapseOn_ShowsTheCollectionInsteadOfItsTitles()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var films = await SeedFilmsAsync(library.Id, ("Zebra", 2001), ("Alpha 1", 2010), ("Alpha 2", 2012), ("Alpha 3", 2015), ("Middle", 2005));
        var collection = await AddCollectionAsync("Alpha Collection", films[1], films[2], films[3]);

        // Act
        var before = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(1, 20), Cancel);
        await SetCollapseAsync(library.Id, true);
        var after = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(1, 20), Cancel);
        var paged = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(2, 2), Cancel);
        var window = await queries.ListByLibraryAsync(library.Id, profile, offset: 1, limit: 300, includeTotalCount: false, Cancel);

        // Assert
        before.TotalItems.Should().Be(5);
        after.TotalItems.Should().Be(3);
        after.Items.Select(item => item.Title).Should().Equal("Alpha Collection", "Middle", "Zebra");
        var entry = after.Items[0];
        (entry.Id, entry.Kind, entry.LibraryId).Should().Be((collection, ItemKind.Collection, library.Id));
        entry.Year.Should().Be(2010, "the first year of its titles");
        paged.Items.Select(item => item.Title).Should().Equal("Zebra");
        paged.TotalItems.Should().Be(3);
        window.Items.Select(item => item.Title).Should().Equal("Middle", "Zebra");
        window.TotalCount.Should().Be(0);
    }

    /// <summary>
    /// Verifies the rules: a title in two collections shows each collection once and not itself, a title in none shows itself,
    /// a profile's own collection never collapses the library, and a profile that may see none of the titles lists nothing.
    /// </summary>
    [Fact]
    public async Task ListByLibraryAsync_TitleInSeveralCollections_ShowsEachCollectionOnce()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var stranger = (await SeedAccountAsync(hasAllLibraries: false)).Profiles[0].Id;
        var library = await SeedLibraryAsync();
        await SetCollapseAsync(library.Id, true);
        var films = await SeedFilmsAsync(library.Id, ("One", 2000), ("Two", 2001), ("Three", 2002), ("Four", 2003));
        await AddCollectionAsync("Saga", films[0], films[1]);
        await AddCollectionAsync("Duo", films[1], films[2]);
        await AddProfileCollectionAsync("Mine", films[3], account.Profiles[0].Id);

        // Act
        var seen = await queries.ListByLibraryAsync(library.Id, account.Profiles[0].Id, new PageRequest(1, 20), Cancel);
        var hidden = await queries.ListByLibraryAsync(library.Id, stranger, new PageRequest(1, 20), Cancel);

        // Assert
        seen.Items.Select(item => (item.Title, item.Kind)).Should().Equal(
            ("Duo", ItemKind.Collection), ("Four", ItemKind.Movie), ("Saga", ItemKind.Collection));
        hidden.Items.Should().BeEmpty();
        hidden.TotalItems.Should().Be(0);
    }

    /// <summary>
    /// Verifies the play queue: the visible titles with a file in the collection's order, starting at the first one not played
    /// (resuming its position), at the first one when all are played, and with nothing for a collection without playable titles.
    /// </summary>
    [Fact]
    public async Task ListPlayableAsync_Members_AreOrderedWithTheirProgress()
    {
        // Arrange
        var play = await GetAsync<ICollectionPlayQueries>();
        var states = await GetAsync<Stratos.Core.Playback.IPlaybackStateRepository>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var films = await SeedFilmsAsync(library.Id, ("C", 2003), ("A", 2001), ("B", 2002));
        var collection = await AddCollectionAsync("Trilogy", films[0], films[1], films[2]);
        var empty = await AddCollectionAsync("Nothing");

        // Act
        var fresh = await play.ListPlayableAsync(collection, profile, Cancel);
        await states.SaveAsync(Stratos.Core.Playback.PlaybackState.Create(profile, films[1], 6_000_000, true, _now).Value, Cancel);
        await states.SaveAsync(Stratos.Core.Playback.PlaybackState.Create(profile, films[2], 120_000, false, _now).Value, Cancel);
        var started = await play.ListPlayableAsync(collection, profile, Cancel);
        var none = await play.ListPlayableAsync(empty, profile, Cancel);

        // Assert
        fresh.Select(member => member.ItemId).Should().Equal(films[1], films[2], films[0]);
        fresh.Should().OnlyContain(member => !member.IsPlayed && member.PositionMs == 0);
        started.Select(member => (member.ItemId, member.IsPlayed, member.PositionMs)).Should().Equal(
            (films[1], true, 6_000_000L), (films[2], false, 120_000L), (films[0], false, 0L));
        none.Should().BeEmpty();
    }

    private async Task<Guid[]> SeedFilmsAsync(Guid libraryId, params (string Title, int Year)[] films)
    {
        var items = await GetAsync<IMediaItemRepository>();
        var library = (await (await GetAsync<Libraries.ILibraryRepository>()).GetByIdAsync(libraryId, Cancel))!;
        var ids = new List<Guid>();
        foreach (var (title, year) in films)
        {
            var item = MediaItem.Create(
                Guid.CreateVersion7(), libraryId, ItemKind.Movie, title, _now, year: year, rootId: library.Roots[0].Id, path: title.Replace(' ', '_') + ".mkv").Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            ids.Add(item.Id);
        }

        return [.. ids];
    }

    private async Task<Guid> AddCollectionAsync(string name, params Guid[] itemIds) => await AddCollectionAsync(name, itemIds, null);

    private async Task<Guid> AddProfileCollectionAsync(string name, Guid itemId, Guid profileId) => await AddCollectionAsync(name, [itemId], profileId);

    private async Task<Guid> AddCollectionAsync(string name, Guid[] itemIds, Guid? profileId)
    {
        var collection = Collection.Create(Guid.CreateVersion7(), profileId, name, null, null, CollectionOrder.Release, null, _now).Value;
        collection.AddItems(itemIds, null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        await (await GetAsync<ICollectionRepository>()).AddAsync(collection, Cancel);
        return collection.Id;
    }

    private async Task SetCollapseAsync(Guid libraryId, bool collapse) =>
        (await (await GetAsync<ICollectionAutomationStore>()).SetSettingsAsync(libraryId, new LibraryCollectionSettings(false, 2, collapse), Cancel)).Should().BeTrue();
}
