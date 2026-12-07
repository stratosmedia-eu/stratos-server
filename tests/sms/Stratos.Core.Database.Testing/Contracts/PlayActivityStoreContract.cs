// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IPlayActivityStore"/> must have on every database provider (SSM-10.2): numbers per day add up,
/// the top lists order by use and carry the title or name, and old days can be removed. Each provider's test project
/// derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class PlayActivityStoreContract(TestDatabase database) : RepositoryContract(database)
{
    // The tests of a class share one database, so each uses days of its own and reads only those.
    private static readonly DateOnly _day = new(2020, 3, 10);
    private static readonly DateOnly _topDay = new(2021, 3, 10);
    private static readonly DateOnly _oldDay = new(2001, 1, 1);

    /// <summary>Verifies that adding to the same profile, item and day sums, and that days are listed oldest first from the start day on.</summary>
    [Fact]
    public async Task AddAsync_SameDayTwice_SumsAndListsByDay()
    {
        // Arrange
        var store = await GetAsync<IPlayActivityStore>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);

        // Act
        await store.AddAsync(profile, item.Id, _day, 1, 60_000, Cancel);
        await store.AddAsync(profile, item.Id, _day, 0, 30_000, Cancel);
        await store.AddAsync(profile, item.Id, _day.AddDays(-1), 1, 10_000, Cancel);
        await store.AddAsync(profile, item.Id, _day.AddDays(-9), 1, 5_000, Cancel);
        var days = (await store.GetDaysAsync(_day.AddDays(-2), Cancel)).Where(each => each.Day <= _day).ToArray();

        // Assert
        days.Should().Equal(new PlayActivityDay(_day.AddDays(-1), 1, 10_000), new PlayActivityDay(_day, 1, 90_000));
    }

    /// <summary>Verifies that the top items are ordered by plays and carry their titles, and the top profiles by watch time and carry their names.</summary>
    [Fact]
    public async Task GetTop_TwoItemsAndProfiles_OrderedWithNames()
    {
        // Arrange
        var store = await GetAsync<IPlayActivityStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (first, second) = (account.Profiles[0], account.Profiles[1]);
        var library = await SeedLibraryAsync();
        var popular = await SeedItemAsync(library.Id);
        var quiet = await SeedItemAsync(library.Id);
        await store.AddAsync(first.Id, popular.Id, _topDay, 3, 1_000, Cancel);
        await store.AddAsync(second.Id, popular.Id, _topDay, 2, 2_000, Cancel);
        await store.AddAsync(second.Id, quiet.Id, _topDay, 1, 900_000, Cancel);

        // Act
        var items = (await store.GetTopItemsAsync(_topDay, 100, Cancel)).Where(each => each.ItemId == popular.Id || each.ItemId == quiet.Id).ToArray();
        var profiles = (await store.GetTopProfilesAsync(_topDay, 100, Cancel)).Where(each => each.ProfileId == first.Id || each.ProfileId == second.Id).ToArray();
        var limited = await store.GetTopItemsAsync(_topDay, 1, Cancel);

        // Assert
        items.Select(each => (each.ItemId, each.Plays, each.WatchMs)).Should().Equal((popular.Id, 5, 3_000L), (quiet.Id, 1, 900_000L));
        items[0].Title.Should().Be(popular.Title);
        profiles.Select(each => (each.ProfileId, each.Plays, each.WatchMs)).Should().Equal((second.Id, 3, 902_000L), (first.Id, 3, 1_000L));
        profiles[0].Name.Should().Be(second.Name);
        limited.Should().HaveCount(1);
    }

    /// <summary>Verifies that pruning removes only the days before the given one.</summary>
    [Fact]
    public async Task PruneAsync_OldDays_RemovesOnlyThose()
    {
        // Arrange
        var store = await GetAsync<IPlayActivityStore>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await store.AddAsync(account.Profiles[0].Id, item.Id, _oldDay, 1, 1_000, Cancel);
        await store.AddAsync(account.Profiles[0].Id, item.Id, _oldDay.AddDays(300), 1, 2_000, Cancel);

        // Act
        var removed = await store.PruneAsync(_oldDay.AddDays(200), Cancel);
        var days = (await store.GetDaysAsync(_oldDay, Cancel)).Where(each => each.Day < new DateOnly(2002, 1, 1)).ToArray();

        // Assert
        removed.Should().Be(1);
        days.Should().Equal(new PlayActivityDay(_oldDay.AddDays(300), 1, 2_000));
        (await store.GetTopItemsAsync(_oldDay, 100, Cancel)).Where(each => each.ItemId == item.Id).Select(each => each.Plays).Should().Equal(1);
        (await store.GetTopProfilesAsync(_oldDay, 100, Cancel)).Where(each => each.ProfileId == account.Profiles[0].Id).Select(each => each.WatchMs).Should().Equal(2_000L);
    }
}
