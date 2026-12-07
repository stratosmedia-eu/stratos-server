// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Watchlist;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IWatchlistStore"/> must have on every database provider (PROG-06): a profile's list is its own, adding
/// twice keeps the first time, the list pages newest first through the visibility filter (D-13, M1 of the 2026-10-31 audit), and deleting an item removes it from the lists.
/// Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class WatchlistStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _first = new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a list belongs to its profile, that adding twice keeps the first time, and that removing reports whether there was an item.</summary>
    [Fact]
    public async Task AddAsync_TwoProfiles_EachListIsItsOwn()
    {
        // Arrange
        var store = await GetAsync<IWatchlistStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (mine, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);

        // Act
        await store.AddAsync(mine, item.Id, _first, Cancel);
        await store.AddAsync(mine, item.Id, _first.AddDays(5), Cancel);
        var mineHas = await store.ContainsAsync(mine, [item.Id], Cancel);
        var otherHas = await store.ContainsAsync(other, [item.Id], Cancel);
        var removed = await store.RemoveAsync(mine, item.Id, Cancel);
        var removedAgain = await store.RemoveAsync(mine, item.Id, Cancel);

        // Assert
        mineHas.Should().ContainSingle().Which.Should().Be(item.Id);
        otherHas.Should().BeEmpty("another profile's list is not this one");
        removed.Should().BeTrue();
        removedAgain.Should().BeFalse();
    }

    /// <summary>Verifies that the list pages newest first, and that an item in a library the profile may not see is left out.</summary>
    [Fact]
    public async Task ListAsync_NewestFirstThroughTheVisibilityFilter()
    {
        // Arrange
        var store = await GetAsync<IWatchlistStore>();
        var account = await SeedAccountAsync(extraProfiles: 0, hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var visible = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        var older = await SeedItemAsync(visible.Id);
        var newer = await SeedItemAsync(visible.Id);
        var secret = await SeedItemAsync(hidden.Id);
        await store.AddAsync(profile, older.Id, _first, Cancel);
        await store.AddAsync(profile, newer.Id, _first.AddDays(1), Cancel);
        await store.AddAsync(profile, secret.Id, _first.AddDays(2), Cancel);

        // Act
        var (ids, total) = await store.ListAsync(profile, 0, 10, Cancel);
        var (page, _) = await store.ListAsync(profile, 1, 1, Cancel);

        // Assert
        total.Should().Be(2);
        ids.Should().Equal(newer.Id, older.Id);
        page.Should().ContainSingle().Which.Should().Be(older.Id);
    }

    /// <summary>Verifies that taking a library away from the account hides its items on the list at once, in the page and in the total.</summary>
    [Fact]
    public async Task ListAsync_LibraryTakenAway_ItemsLeaveTheListAndTheTotal()
    {
        // Arrange
        var store = await GetAsync<IWatchlistStore>();
        var account = await SeedAccountAsync(extraProfiles: 0, hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var access = await GetAsync<ILibraryAccessStore>();
        await access.ReplaceAsync(account.Id, [library.Id], Cancel);
        await store.AddAsync(profile, item.Id, _first, Cancel);

        // Act
        var (before, beforeTotal) = await store.ListAsync(profile, 0, 10, Cancel);
        await access.ReplaceAsync(account.Id, [], Cancel);
        var (after, afterTotal) = await store.ListAsync(profile, 0, 10, Cancel);

        // Assert
        before.Should().ContainSingle();
        beforeTotal.Should().Be(1);
        after.Should().BeEmpty();
        afterTotal.Should().Be(0);
    }

    /// <summary>Verifies that deleting an item takes it off the lists.</summary>
    [Fact]
    public async Task ItemDelete_RemovesItFromTheList()
    {
        // Arrange
        var store = await GetAsync<IWatchlistStore>();
        var account = await SeedAccountAsync(extraProfiles: 0);
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await store.AddAsync(profile, item.Id, _first, Cancel);

        // Act
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);

        // Assert
        (await store.ContainsAsync(profile, [item.Id], Cancel)).Should().BeEmpty();
    }
}
