// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IItemImageStore"/> must have on every database provider (VID-04.2).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemImageStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _modified = new(2026, 10, 12, 8, 30, 0, TimeSpan.Zero);

    /// <summary>Verifies that an item without images has an empty list.</summary>
    [Fact]
    public async Task ListAsync_ItemWithoutImages_ReturnsEmpty()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();

        // Act
        var images = await store.ListAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        images.Should().BeEmpty();
    }

    /// <summary>Verifies that stored images, local and remote, come back as saved, grouped by role (in the order of the role names) and ordered by position.</summary>
    [Fact]
    public async Task ReplaceAsync_LocalAndRemoteImages_ComeBackOrdered()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var (library, item) = await SeedAsync();
        var rootId = library.Roots[0].Id;
        ItemImage[] images =
        [
            Image(item.Id, ImageType.Thumb, 0, ImageSource.Remote, null, "https://image.example/t/original/a.jpg"),
            Image(item.Id, ImageType.Backdrop, 1, ImageSource.Local, rootId, "Film/fanart2.jpg"),
            Image(item.Id, ImageType.Primary, 0, ImageSource.Local, rootId, "Film/poster.jpg"),
            Image(item.Id, ImageType.Backdrop, 0, ImageSource.Local, rootId, "Film/fanart.jpg"),
        ];

        // Act
        await store.ReplaceAsync(item.Id, images, Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Select(image => (image.Type, image.Position)).Should().Equal(
            (ImageType.Backdrop, 0), (ImageType.Backdrop, 1), (ImageType.Primary, 0), (ImageType.Thumb, 0));
        stored.Should().BeEquivalentTo(images);
    }

    /// <summary>Verifies that an embedded image (a cover inside a media file, MUS-02) is stored with its root and comes back as saved.</summary>
    [Fact]
    public async Task ReplaceAsync_EmbeddedImage_RoundTrips()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var (library, item) = await SeedAsync();
        var image = Image(item.Id, ImageType.Primary, 0, ImageSource.Embedded, library.Roots[0].Id, "Artist/Album/01.flac");

        // Act
        await store.ReplaceAsync(item.Id, [image], Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Should().ContainSingle().Which.Should().Be(image);
    }

    /// <summary>Verifies that a second call replaces the images and an empty list removes them all.</summary>
    [Fact]
    public async Task ReplaceAsync_AgainOrWithNothing_ReplacesEverything()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var (library, item) = await SeedAsync();
        var rootId = library.Roots[0].Id;
        await store.ReplaceAsync(item.Id, [Image(item.Id, ImageType.Primary, 0, ImageSource.Local, rootId, "a.jpg")], Cancel);

        // Act
        await store.ReplaceAsync(item.Id, [Image(item.Id, ImageType.Logo, 0, ImageSource.Local, rootId, "b.png")], Cancel);
        var replaced = await store.ListAsync(item.Id, Cancel);
        await store.ReplaceAsync(item.Id, [], Cancel);
        var emptied = await store.ListAsync(item.Id, Cancel);

        // Assert
        replaced.Select(image => image.Type).Should().Equal(ImageType.Logo);
        emptied.Should().BeEmpty();
    }

    /// <summary>Verifies that listing several items returns the images of exactly those items.</summary>
    [Fact]
    public async Task ListAsync_SeveralItems_ReturnsOnlyTheirImages()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var library = await SeedLibraryAsync();
        var rootId = library.Roots[0].Id;
        var first = await SeedItemAsync(library.Id, rootId);
        var second = await SeedItemAsync(library.Id, rootId);
        var third = await SeedItemAsync(library.Id, rootId);
        foreach (var item in new[] { first, second, third })
        {
            await store.ReplaceAsync(item.Id, [Image(item.Id, ImageType.Primary, 0, ImageSource.Local, rootId, $"{item.Id:N}.jpg")], Cancel);
        }

        // Act
        var images = await store.ListAsync([first.Id, third.Id], Cancel);

        // Assert
        images.Select(image => image.ItemId).Should().BeEquivalentTo([first.Id, third.Id]);
    }

    /// <summary>Verifies that an image of another item is refused.</summary>
    [Fact]
    public async Task ReplaceAsync_ImageOfAnotherItem_Throws()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var (library, item) = await SeedAsync();

        // Act
        var act = () => store.ReplaceAsync(item.Id, [Image(Guid.CreateVersion7(), ImageType.Primary, 0, ImageSource.Local, library.Roots[0].Id, "a.jpg")], Cancel);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that deleting an item deletes its image records.</summary>
    [Fact]
    public async Task DeleteAsync_ItemWithImages_RemovesTheImages()
    {
        // Arrange
        var store = await GetAsync<IItemImageStore>();
        var (library, item) = await SeedAsync();
        await store.ReplaceAsync(item.Id, [Image(item.Id, ImageType.Primary, 0, ImageSource.Local, library.Roots[0].Id, "a.jpg")], Cancel);

        // Act
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);
        var images = await store.ListAsync(item.Id, Cancel);

        // Assert
        images.Should().BeEmpty();
    }

    private async Task<(Libraries.Library Library, MediaItem Item)> SeedAsync()
    {
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        return (library, item);
    }

    private static ItemImage Image(Guid itemId, ImageType type, int position, ImageSource source, Guid? rootId, string location) =>
        new(itemId, type, position, source, rootId, location, ItemImage.CreateTag(itemId, type, position, location, 1234, _modified), "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 600, 900, _modified);
}
