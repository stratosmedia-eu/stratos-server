// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Favorites;
using Stratos.Core.Items.Queries;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IFavoriteRepository"/> must have on every database provider (GAPS #92), read back through the
/// browse queries as the apps see it. Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class FavoriteRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _marked = new(2026, 10, 23, 20, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a mark shows on the item for that profile only, that marking twice changes nothing, and that the filter lists exactly the marked items.</summary>
    [Fact]
    public async Task AddAsync_MarkedItem_ShowsForThatProfileOnly()
    {
        // Arrange
        var favorites = await GetAsync<IFavoriteRepository>();
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (viewer, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedLibraryAsync();
        var marked = await SeedItemAsync(library.Id);
        var plain = await SeedItemAsync(library.Id);

        // Act
        await favorites.AddAsync(viewer, marked.Id, _marked, Cancel);
        await favorites.AddAsync(viewer, marked.Id, _marked.AddHours(1), Cancel);
        var all = await queries.QueryAsync(new BrowseQuery { ProfileId = viewer, ParentId = library.Id, Recursive = true }, Cancel);
        var onlyFavorites = await queries.QueryAsync(new BrowseQuery { ProfileId = viewer, ParentId = library.Id, Recursive = true, Favorite = true }, Cancel);
        var notFavorites = await queries.QueryAsync(new BrowseQuery { ProfileId = viewer, ParentId = library.Id, Recursive = true, Favorite = false }, Cancel);
        var forOther = await queries.QueryAsync(new BrowseQuery { ProfileId = other, ParentId = library.Id, Recursive = true, Favorite = true }, Cancel);
        var detail = await queries.GetAsync(marked.Id, viewer, Cancel);

        // Assert
        all.Items.ToDictionary(item => item.Id, item => item.UserIsFavorite).Should().BeEquivalentTo(new Dictionary<Guid, bool> { [marked.Id] = true, [plain.Id] = false });
        onlyFavorites.Items.Select(item => item.Id).Should().Equal(marked.Id);
        onlyFavorites.TotalCount.Should().Be(1);
        notFavorites.Items.Select(item => item.Id).Should().Equal(plain.Id);
        forOther.Items.Should().BeEmpty();
        detail!.UserIsFavorite.Should().BeTrue();
    }

    /// <summary>Verifies that removing a mark reports whether there was one, and that the item is no longer a favourite afterwards.</summary>
    [Fact]
    public async Task RemoveAsync_MarkedAndUnmarked_ReportsAndClears()
    {
        // Arrange
        var favorites = await GetAsync<IFavoriteRepository>();
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await favorites.AddAsync(profile, item.Id, _marked, Cancel);

        // Act
        var first = await favorites.RemoveAsync(profile, item.Id, Cancel);
        var second = await favorites.RemoveAsync(profile, item.Id, Cancel);
        var detail = await queries.GetAsync(item.Id, profile, Cancel);

        // Assert
        first.Should().BeTrue();
        second.Should().BeFalse();
        detail!.UserIsFavorite.Should().BeFalse();
    }
}
