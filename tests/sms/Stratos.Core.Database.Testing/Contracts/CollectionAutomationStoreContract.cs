// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Sdk;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="ICollectionAutomationStore"/> must have on every database provider (COLL-02): the library
/// switches, the grouping of titles by an external identifier, and the artwork of collections.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class CollectionAutomationStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that the switches of a new library are off with two titles, can be set, and that a library that does not exist has none.</summary>
    [Fact]
    public async Task Settings_NewLibrary_CanBeSetAndRead()
    {
        // Arrange
        var store = await GetAsync<ICollectionAutomationStore>();
        var library = await SeedLibraryAsync();

        // Act
        var before = await store.GetSettingsAsync(library.Id, Cancel);
        var set = await store.SetSettingsAsync(library.Id, new LibraryCollectionSettings(true, 3, true), Cancel);
        var after = await store.GetSettingsAsync(library.Id, Cancel);
        var missing = await store.GetSettingsAsync(Guid.CreateVersion7(), Cancel);
        var setMissing = await store.SetSettingsAsync(Guid.CreateVersion7(), LibraryCollectionSettings.Default, Cancel);

        // Assert
        before.Should().Be(new LibraryCollectionSettings(false, 2, false));
        set.Should().BeTrue();
        after.Should().Be(new LibraryCollectionSettings(true, 3, true));
        missing.Should().BeNull();
        setMissing.Should().BeFalse();
    }

    /// <summary>Verifies that titles are grouped by the identifier they carry, only within the library asked for, and that titles without it are left out.</summary>
    [Fact]
    public async Task ListExternalIdGroupsAsync_TitlesWithAnIdentifier_AreGroupedPerLibrary()
    {
        // Arrange
        var store = await GetAsync<ICollectionAutomationStore>();
        var library = await SeedLibraryAsync();
        var other = await SeedLibraryAsync();
        var first = await AddFilmAsync(library.Id, ("tmdb_collection", "86066"), ("tmdb", "1"));
        var second = await AddFilmAsync(library.Id, ("tmdb_collection", "86066"));
        var third = await AddFilmAsync(library.Id, ("tmdb_collection", "10"));
        await AddFilmAsync(library.Id, ("tmdb", "2"));
        await AddFilmAsync(other.Id, ("tmdb_collection", "86066"));

        // Act
        var groups = await store.ListExternalIdGroupsAsync(library.Id, "tmdb_collection", Cancel);
        var none = await store.ListExternalIdGroupsAsync(library.Id, "tvdb", Cancel);
        var bad = () => store.ListExternalIdGroupsAsync(library.Id, "x\"; DROP", Cancel);

        // Assert
        groups.Select(group => group.Key).Should().Equal("10", "86066");
        groups[0].ItemIds.Should().Equal(third);
        groups[1].ItemIds.Should().BeEquivalentTo([first, second]);
        none.Should().BeEmpty();
        await bad.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that artwork comes back as stored, is replaced as a whole, is refused for another owner, and goes with its collection.</summary>
    [Fact]
    public async Task Images_OfACollection_RoundTripAndCascade()
    {
        // Arrange
        var store = await GetAsync<ICollectionAutomationStore>();
        var collections = await GetAsync<ICollectionRepository>();
        var collection = Collection.Create(Guid.CreateVersion7(), null, "Minions Collection", null, null, CollectionOrder.Release, new CollectionSource("tmdb_collection", "86066"), _now).Value;
        await collections.AddAsync(collection, Cancel);
        ItemImage[] images =
        [
            Image(collection.Id, ImageType.Backdrop, "https://image.example/b.jpg"),
            Image(collection.Id, ImageType.Primary, "https://image.example/p.jpg"),
        ];

        // Act
        await store.ReplaceImagesAsync(collection.Id, images, Cancel);
        var stored = await store.ListImagesAsync(collection.Id, Cancel);
        await store.ReplaceImagesAsync(collection.Id, [images[1]], Cancel);
        var replaced = await store.ListImagesAsync(collection.Id, Cancel);
        var wrong = () => store.ReplaceImagesAsync(collection.Id, [Image(Guid.CreateVersion7(), ImageType.Primary, "https://image.example/x.jpg")], Cancel);
        await collections.DeleteAsync(collection.Id, Cancel);
        var afterDelete = await store.ListImagesAsync(collection.Id, Cancel);

        // Assert
        stored.Select(image => image.Type).Should().Equal(ImageType.Backdrop, ImageType.Primary);
        stored.Should().BeEquivalentTo(images);
        replaced.Should().Equal(images[1]);
        await wrong.Should().ThrowAsync<ArgumentException>();
        afterDelete.Should().BeEmpty();
    }

    /// <summary>Verifies that an uploaded picture (COLL-05) is stored with source <c>uploaded</c> and comes back as <see cref="ImageSource.Uploaded"/> next to a remote one.</summary>
    [Fact]
    public async Task Images_Uploaded_ComeBackAsUploaded()
    {
        // Arrange
        var store = await GetAsync<ICollectionAutomationStore>();
        var collections = await GetAsync<ICollectionRepository>();
        var collection = Collection.Create(Guid.CreateVersion7(), null, "Own artwork " + Guid.NewGuid().ToString("N")[..6], null, null, CollectionOrder.Release, null, _now).Value;
        await collections.AddAsync(collection, Cancel);
        var uploaded = Image(collection.Id, ImageType.Primary, collection.Id.ToString("N") + "/0123456789abcdef0123456789abcdef.jpg") with { Source = ImageSource.Uploaded };
        var remote = Image(collection.Id, ImageType.Backdrop, "https://image.example/b.jpg");

        // Act
        await store.ReplaceImagesAsync(collection.Id, [uploaded, remote], Cancel);
        var stored = await store.ListImagesAsync(collection.Id, Cancel);

        // Assert
        stored.Select(image => (image.Type, image.Source)).Should().Equal((ImageType.Backdrop, ImageSource.Remote), (ImageType.Primary, ImageSource.Uploaded));
        stored.Single(image => image.Type == ImageType.Primary).Should().BeEquivalentTo(uploaded);
    }

    private async Task<Guid> AddFilmAsync(Guid libraryId, params (string Provider, string Value)[] ids)
    {
        var item = MediaItem.Create(
            Guid.CreateVersion7(), libraryId, ItemKind.Movie, "Film " + Guid.NewGuid().ToString("N")[..6], _now,
            externalIds: ExternalIds.Create(ids.Select(each => KeyValuePair.Create(each.Provider, each.Value))).Value).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    private static ItemImage Image(Guid ownerId, ImageType type, string url) =>
        new(ownerId, type, 0, ImageSource.Remote, null, url, "0123456789abcdef", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 600, 900, _now);
}
