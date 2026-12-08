// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="ICollectionQueries"/> must have on every database provider (COLL-01): the visibility filter on
/// collections and their titles (DECISIONS.md D-13), privacy of profile collections (D-14), and the two orders. Each
/// provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class CollectionQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the visibility rule: a profile that may see none of a server collection's titles does not get it (unless it
    /// is a server admin, which gets it with a count of 0); a profile that may see one title gets it with that title only;
    /// another profile's collection never appears; its own always does, even empty.
    /// </summary>
    [Fact]
    public async Task ListAndGet_ServerAndProfileCollections_FollowTheVisibilityFilter()
    {
        // Arrange
        var queries = await GetAsync<ICollectionQueries>();
        var seenLibrary = await SeedLibraryAsync();
        var hiddenLibrary = await SeedLibraryAsync();
        var seenItem = await SeedItemAsync(seenLibrary.Id);
        var hiddenItem = await SeedItemAsync(hiddenLibrary.Id);
        var viewer = await SeedAccountAsync(hasAllLibraries: false);
        var other = await SeedAccountAsync();
        var viewerProfile = viewer.Profiles[0].Id;
        var otherProfile = other.Profiles[0].Id;

        var mixed = await SeedCollectionAsync(null, "B Mixed", seenItem.Id, hiddenItem.Id);
        var hidden = await SeedCollectionAsync(null, "C Hidden", hiddenItem.Id);
        var own = await SeedCollectionAsync(viewerProfile, "A Own");
        var foreign = await SeedCollectionAsync(otherProfile, "D Foreign", seenItem.Id);

        // Act: the viewer's account may see one library only.
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(viewer.Id, [seenLibrary.Id], Cancel);
        var listed = await queries.ListAsync(viewerProfile, isServerAdmin: false, new PageRequest(1, 20), Cancel);
        var asAdmin = await queries.ListAsync(viewerProfile, isServerAdmin: true, new PageRequest(1, 20), Cancel);
        var mixedSeen = await queries.GetAsync(mixed.Id, viewerProfile, isServerAdmin: false, Cancel);
        var hiddenSeen = await queries.GetAsync(hidden.Id, viewerProfile, isServerAdmin: false, Cancel);
        var hiddenAsAdmin = await queries.GetAsync(hidden.Id, viewerProfile, isServerAdmin: true, Cancel);
        var foreignSeen = await queries.GetAsync(foreign.Id, viewerProfile, isServerAdmin: true, Cancel);
        var mixedItems = await queries.ListItemIdsAsync(mixed.Id, viewerProfile, Cancel);
        var foreignItems = await queries.ListItemIdsAsync(foreign.Id, viewerProfile, Cancel);

        // Assert
        listed.Items.Select(each => each.Id).Should().Equal(own.Id, mixed.Id);
        // Other tests of this class share the database and add server collections of their own.
        Guid[] mine = [own.Id, mixed.Id, hidden.Id, foreign.Id];
        asAdmin.Items.Where(each => mine.Contains(each.Id)).Select(each => (each.Id, each.ItemCount)).Should().Equal((own.Id, 0), (mixed.Id, 1), (hidden.Id, 0));
        mixedSeen!.ItemCount.Should().Be(1);
        mixedSeen.Owner.Should().Be(CollectionOwner.Server);
        mixedSeen.Name.Should().Be("B Mixed");
        mixedSeen.DateCreated.Should().Be(_now);
        listed.Items[0].Owner.Should().Be(CollectionOwner.Profile);
        hiddenSeen.Should().BeNull("a collection with none of the profile's titles does not exist for it");
        hiddenAsAdmin!.ItemCount.Should().Be(0);
        foreignSeen.Should().BeNull("another profile's collection is private, even to a server admin");
        mixedItems.Should().Equal(seenItem.Id);
        foreignItems.Should().BeEmpty();
    }

    /// <summary>Verifies the two orders: release (year, unknown years last, then title) and by hand (position).</summary>
    [Fact]
    public async Task ListItemIdsAsync_YearedTitles_ReleaseAndManualOrder()
    {
        // Arrange
        var queries = await GetAsync<ICollectionQueries>();
        var repository = await GetAsync<ICollectionRepository>();
        var library = await SeedLibraryAsync();
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var late = await SeedTitleAsync(library.Id, "Despicable Me 3", 2017);
        var unknown = await SeedTitleAsync(library.Id, "Minions: The Rise of Gru", null);
        var early = await SeedTitleAsync(library.Id, "Despicable Me", 2010);
        var sameYearB = await SeedTitleAsync(library.Id, "Minions B", 2015);
        var sameYearA = await SeedTitleAsync(library.Id, "Minions A", 2015);
        var collection = await SeedCollectionAsync(null, "Minions", late, unknown, early, sameYearB, sameYearA);

        // Act
        var release = await queries.ListItemIdsAsync(collection.Id, profileId, Cancel);
        collection.Reorder([unknown, early], _now.AddMinutes(1)).IsSuccess.Should().BeTrue();
        await repository.UpdateAsync(collection, Cancel);
        var manual = await queries.ListItemIdsAsync(collection.Id, profileId, Cancel);

        // Assert
        release.Should().Equal(early, sameYearA, sameYearB, late, unknown);
        manual.Should().Equal(unknown, early, late, sameYearB, sameYearA);
        (await queries.GetAsync(collection.Id, profileId, isServerAdmin: false, Cancel))!.Order.Should().Be(CollectionOrder.Manual);
    }

    /// <summary>Verifies paging: the slice by sort name, and the total of every collection the profile sees.</summary>
    [Fact]
    public async Task ListAsync_Paged_ReturnsTheSliceAndTheTotal()
    {
        // Arrange
        var queries = await GetAsync<ICollectionQueries>();

        // An account without libraries: the server collections other tests of this class leave in the shared database hold
        // titles it may not see, so it sees only its own profile's collections.
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profileId = account.Profiles[0].Id;
        var names = new[] { "Echo", "alpha", "Delta", "Bravo", "Charlie" };
        foreach (var name in names)
        {
            await SeedCollectionAsync(profileId, name);
        }

        // Act
        var second = await queries.ListAsync(profileId, isServerAdmin: false, new PageRequest(2, 2), Cancel);
        var window = await queries.ListAsync(profileId, isServerAdmin: false, offset: 1, limit: 300, includeTotalCount: false, Cancel);

        // Assert
        second.TotalItems.Should().Be(5);
        second.Items.Select(each => each.Name).Should().Equal("Charlie", "Delta");
        window.Items.Select(each => each.Name).Should().Equal("Bravo", "Charlie", "Delta", "Echo");
        window.TotalCount.Should().Be(0);
    }

    /// <summary>
    /// Verifies that the list and the single read carry a collection's own primary picture (tag URL, BlurHash, size) and leave
    /// <see cref="CollectionDto.Image"/> empty for one without, and that only the picture at position 0 counts.
    /// </summary>
    [Fact]
    public async Task ListAndGet_CollectionWithPicture_CarryItInTheSameQuery()
    {
        // Arrange
        var queries = await GetAsync<ICollectionQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var profileId = account.Profiles[0].Id;
        var withPicture = await SeedCollectionAsync(profileId, "A With picture");
        var without = await SeedCollectionAsync(profileId, "B Without");
        var backdropOnly = await SeedCollectionAsync(profileId, "C Backdrop only");
        await (await GetAsync<ICollectionAutomationStore>()).ReplaceImagesAsync(
            withPicture.Id,
            [new ItemImage(withPicture.Id, ImageType.Primary, 0, ImageSource.Uploaded, null, "pics/a.jpg", "tag-a", "LEHV6nWB2yk8", 600, 900, _now)],
            Cancel);
        await (await GetAsync<ICollectionAutomationStore>()).ReplaceImagesAsync(
            backdropOnly.Id,
            [new ItemImage(backdropOnly.Id, ImageType.Backdrop, 0, ImageSource.Remote, null, "https://example.test/b.jpg", "tag-b", "LEHV6nWB2yk8", 1920, 1080, _now)],
            Cancel);

        // Act
        var listed = await queries.ListAsync(profileId, isServerAdmin: false, new PageRequest(1, 20), Cancel);
        var single = await queries.GetAsync(withPicture.Id, profileId, isServerAdmin: false, Cancel);

        // Assert
        listed.Items.Select(each => each.Id).Should().Equal(withPicture.Id, without.Id, backdropOnly.Id);
        var expected = new ImageInfoDto(ImageType.Primary, CollectionImageUrl.For(withPicture.Id, "tag-a"), "LEHV6nWB2yk8", 600, 900);
        listed.Items[0].Image.Should().Be(expected);
        listed.Items[1].Image.Should().BeNull();
        listed.Items[2].Image.Should().BeNull();
        single!.Image.Should().Be(expected);
    }

    /// <summary>Verifies direct and series memberships, including automatic collections and the asking profile's privacy and visible counts.</summary>
    [Fact]
    public async Task ListContainingItemAsync_VisibleTitles_ReturnsOnlyVisibleMemberships()
    {
        var queries = await GetAsync<ICollectionQueries>();
        var items = await GetAsync<IMediaItemRepository>();
        var collections = await GetAsync<ICollectionRepository>();
        var viewer = await SeedAccountAsync(hasAllLibraries: false);
        var viewerProfile = viewer.Profiles[0].Id;
        var other = await SeedAccountAsync();
        var films = await SeedLibraryAsync(name: "Allowed films");
        var shows = await SeedLibraryAsync(name: "Allowed shows", content: LibraryContent.Series);
        var hidden = await SeedLibraryAsync(name: "Hidden films");
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(viewer.Id, [films.Id, shows.Id], Cancel);
        var film = await SeedItemAsync(films.Id);
        var unrelated = await SeedItemAsync(films.Id);
        var hiddenFilm = await SeedItemAsync(hidden.Id);
        var series = MediaItem.Create(Guid.CreateVersion7(), shows.Id, ItemKind.Series, "Series", _now).Value;
        var season = MediaItem.Create(Guid.CreateVersion7(), shows.Id, ItemKind.Season, "Season", _now, series.Id).Value;
        var episode = MediaItem.Create(Guid.CreateVersion7(), shows.Id, ItemKind.Episode, "Episode", _now, season.Id).Value;
        var directEpisode = MediaItem.Create(Guid.CreateVersion7(), shows.Id, ItemKind.Episode, "Direct episode", _now, series.Id).Value;
        foreach (var item in new[] { series, season, episode, directEpisode })
        {
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var manual = await SeedCollectionAsync(null, "A Manual", film.Id, series.Id, hiddenFilm.Id);
        var automatic = Collection.Create(Guid.CreateVersion7(), null, "B Automatic", null, null, CollectionOrder.Release, new CollectionSource("tmdbCollection", "42"), _now).Value;
        automatic.AddItems([film.Id], null, isAutomatic: true, _now).IsSuccess.Should().BeTrue();
        await collections.AddAsync(automatic, Cancel);
        var own = await SeedCollectionAsync(viewerProfile, "C Own", series.Id);
        await SeedCollectionAsync(other.Profiles[0].Id, "D Private", film.Id, series.Id);
        await SeedCollectionAsync(null, "E All hidden", hiddenFilm.Id);

        var filmCollections = (await queries.ListContainingItemAsync(film.Id, viewerProfile, Cancel)) ?? [];
        filmCollections.Select(each => each.Id).Should().Equal(manual.Id, automatic.Id);
        filmCollections.Select(each => each.ItemCount).Should().Equal(2, 1);
        filmCollections[1].Source.Should().Be("tmdbCollection");
        foreach (var title in new[] { series, episode, directEpisode })
        {
            ((await queries.ListContainingItemAsync(title.Id, viewerProfile, Cancel)) ?? []).Select(each => each.Id).Should().Equal(manual.Id, own.Id);
        }

        var empty = await queries.ListContainingItemAsync(unrelated.Id, viewerProfile, Cancel);
        empty.Should().NotBeNull().And.BeEmpty();
        (await queries.ListContainingItemAsync(hiddenFilm.Id, viewerProfile, Cancel)).Should().BeNull();
        (await queries.ListContainingItemAsync(Guid.CreateVersion7(), viewerProfile, Cancel)).Should().BeNull();
    }

    private async Task<Collection> SeedCollectionAsync(Guid? profileId, string name, params Guid[] itemIds)
    {
        var collection = Collection.Create(Guid.CreateVersion7(), profileId, name, null, null, CollectionOrder.Release, null, _now).Value;
        collection.AddItems(itemIds, null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        await (await GetAsync<ICollectionRepository>()).AddAsync(collection, Cancel);
        return collection;
    }

    private async Task<Guid> SeedTitleAsync(Guid libraryId, string title, int? year)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, ItemKind.Movie, title, _now, year: year).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }
}
