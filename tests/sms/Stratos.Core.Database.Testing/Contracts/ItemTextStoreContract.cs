// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Texts;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IItemTextStore"/> must have on every database provider (VID-07): the texts come back with the genres
/// in display order, a set replaces everything of an item, and deleting the item deletes its texts. Each provider's test project
/// derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemTextStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _fetched = new(2026, 10, 23, 9, 30, 0, TimeSpan.Zero);

    /// <summary>Verifies that texts and genres come back as stored, that an item without texts gives null, and that a second set replaces the first.</summary>
    [Fact]
    public async Task SetAsync_ThenGet_ReturnsTheTextsAndTheNextSetReplacesThem()
    {
        // Arrange
        var store = await GetAsync<IItemTextStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var other = await SeedItemAsync(library.Id);
        var texts = new ItemTexts(item.Id, "A long plot.", "A tagline.", "Original", 7.5, ["Comedy", "Horror", "Action"], "tmdb", _fetched);

        // Act
        var missing = await store.GetAsync(item.Id, Cancel);
        await store.SetAsync(texts, Cancel);
        var stored = await store.GetAsync(item.Id, Cancel);
        await store.SetAsync(texts with { Overview = "Edited.", Tagline = null, OriginalTitle = null, CommunityRating = null, Genres = ["Drama"], Source = "local" }, Cancel);
        var replaced = await store.GetAsync(item.Id, Cancel);

        // Assert
        missing.Should().BeNull();
        stored.Should().BeEquivalentTo(texts, options => options.WithStrictOrdering());
        replaced!.Overview.Should().Be("Edited.");
        replaced.Tagline.Should().BeNull();
        replaced.CommunityRating.Should().BeNull();
        replaced.Genres.Should().Equal("Drama");
        replaced.Source.Should().Be("local");
        (await store.GetAsync(other.Id, Cancel)).Should().BeNull("another item's texts are not touched");
    }

    /// <summary>Verifies that a batch read returns the texts and ordered genres of the items that have them, leaves out the others, and accepts an empty list.</summary>
    [Fact]
    public async Task ListAsync_SeveralItems_ReturnsTheTextsOfTheOnesThatHaveThem()
    {
        // Arrange
        var store = await GetAsync<IItemTextStore>();
        var library = await SeedLibraryAsync();
        var first = await SeedItemAsync(library.Id);
        var second = await SeedItemAsync(library.Id);
        var without = await SeedItemAsync(library.Id);
        var firstTexts = new ItemTexts(first.Id, "First plot.", "Tag.", null, 8.1, ["Drama", "Action", "Comedy"], "tmdb", _fetched);
        var secondTexts = new ItemTexts(second.Id, null, null, null, null, [], "local", _fetched);
        await store.SetAsync(firstTexts, Cancel);
        await store.SetAsync(secondTexts, Cancel);

        // Act
        var found = await store.ListAsync([first.Id, second.Id, without.Id, first.Id], Cancel);
        var none = await store.ListAsync([], Cancel);

        // Assert
        found.Keys.Should().BeEquivalentTo([first.Id, second.Id]);
        found[first.Id].Should().BeEquivalentTo(firstTexts, options => options.WithStrictOrdering());
        found[second.Id].Should().BeEquivalentTo(secondTexts);
        none.Should().BeEmpty();
    }

    /// <summary>Verifies that deleting the item deletes its texts and genres.</summary>
    [Fact]
    public async Task DeleteItem_DeletesTheTexts()
    {
        // Arrange
        var store = await GetAsync<IItemTextStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await store.SetAsync(new ItemTexts(item.Id, "Plot.", null, null, null, ["Drama"], "local", _fetched), Cancel);

        // Act
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);

        // Assert
        (await store.GetAsync(item.Id, Cancel)).Should().BeNull();
    }
}
