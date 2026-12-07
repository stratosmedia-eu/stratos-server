// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.ProfileRatings;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IProfileRatingRepository"/> must have on every database provider (VID-08.5a): a rating is per profile,
/// a second set replaces the first, removing reports whether there was one, and deleting the item deletes the ratings.
/// Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ProfileRatingRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _rated = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a rating shows for its profile only, and that a second rating replaces the first.</summary>
    [Fact]
    public async Task SetAsync_TwoProfiles_EachKeepsItsOwnRating()
    {
        // Arrange
        var ratings = await GetAsync<IProfileRatingRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (first, second) = (account.Profiles[0].Id, account.Profiles[1].Id);
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);

        // Act
        await ratings.SetAsync(first, item.Id, 7, _rated, Cancel);
        await ratings.SetAsync(second, item.Id, 3, _rated, Cancel);
        await ratings.SetAsync(first, item.Id, 9, _rated.AddDays(1), Cancel);

        // Assert
        (await ratings.GetAsync(first, item.Id, Cancel)).Should().Be(9);
        (await ratings.GetAsync(second, item.Id, Cancel)).Should().Be(3);
    }

    /// <summary>Verifies that removing reports whether a rating existed, and that deleting the item deletes its ratings.</summary>
    [Fact]
    public async Task RemoveAsync_AndItemDelete_ClearTheRating()
    {
        // Arrange
        var ratings = await GetAsync<IProfileRatingRepository>();
        var account = await SeedAccountAsync(extraProfiles: 0);
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var other = await SeedItemAsync(library.Id);
        await ratings.SetAsync(profile, item.Id, 10, _rated, Cancel);
        await ratings.SetAsync(profile, other.Id, 4, _rated, Cancel);

        // Act
        var removed = await ratings.RemoveAsync(profile, item.Id, Cancel);
        var removedAgain = await ratings.RemoveAsync(profile, item.Id, Cancel);
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(other.Id, Cancel);

        // Assert
        removed.Should().BeTrue();
        removedAgain.Should().BeFalse();
        (await ratings.GetAsync(profile, item.Id, Cancel)).Should().BeNull();
        (await ratings.GetAsync(profile, other.Id, Cancel)).Should().BeNull("the item's rating goes with the item");
    }
}
