// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.ExternalRatings;
using Stratos.Core.Items;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IExternalRatingStore"/> must have on every database provider (VID-08.3a): ratings come back in
/// source order, a replace swaps all of an item's ratings, a rating of another item is refused, and deleting the item deletes them.
/// Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ExternalRatingStoreContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a replace stores the ratings with their scale and vote count, and that they come back in source order.</summary>
    [Fact]
    public async Task ReplaceAsync_ThenList_ReturnsTheRatingsInSourceOrder()
    {
        // Arrange
        var store = await GetAsync<IExternalRatingStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var tmdb = Rating(item.Id, ExternalRatingSource.Tmdb, 7.5, 1234);
        var critics = Rating(item.Id, ExternalRatingSource.RottenTomatoesCritics, 88, null);

        // Act
        await store.ReplaceAsync(item.Id, [tmdb, critics], Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Should().Equal(critics, tmdb);
    }

    /// <summary>Verifies that a second replace swaps all ratings of the item and leaves another item's ratings alone.</summary>
    [Fact]
    public async Task ReplaceAsync_Again_SwapsTheRatingsOfThatItemOnly()
    {
        // Arrange
        var store = await GetAsync<IExternalRatingStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var other = await SeedItemAsync(library.Id);
        await store.ReplaceAsync(other.Id, [Rating(other.Id, ExternalRatingSource.Imdb, 6.1, null)], Cancel);
        await store.ReplaceAsync(item.Id, [Rating(item.Id, ExternalRatingSource.Tmdb, 7.5, null)], Cancel);

        // Act
        await store.ReplaceAsync(item.Id, [Rating(item.Id, ExternalRatingSource.Metacritic, 70, 40)], Cancel);

        // Assert
        (await store.ListAsync(item.Id, Cancel)).Should().ContainSingle().Which.Source.Should().Be(ExternalRatingSource.Metacritic);
        (await store.ListAsync(other.Id, Cancel)).Should().ContainSingle("another item's ratings are not touched");
    }

    /// <summary>Verifies that a rating of another item is refused, and that deleting the item deletes its ratings.</summary>
    [Fact]
    public async Task ReplaceAsync_ForeignRatingRefused_AndItemDeleteCascades()
    {
        // Arrange
        var store = await GetAsync<IExternalRatingStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await store.ReplaceAsync(item.Id, [Rating(item.Id, ExternalRatingSource.Tmdb, 7.5, null)], Cancel);

        // Act
        var foreign = () => store.ReplaceAsync(item.Id, [Rating(Guid.CreateVersion7(), ExternalRatingSource.Imdb, 6, null)], Cancel);
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);

        // Assert
        await foreign.Should().ThrowAsync<ArgumentException>();
        (await store.ListAsync(item.Id, Cancel)).Should().BeEmpty();
    }

    private static ExternalRating Rating(Guid itemId, ExternalRatingSource source, double value, int? voteCount) =>
        ExternalRating.Create(itemId, source, value, ExternalRatingSources.ScaleOf(source), voteCount).Value;
}
