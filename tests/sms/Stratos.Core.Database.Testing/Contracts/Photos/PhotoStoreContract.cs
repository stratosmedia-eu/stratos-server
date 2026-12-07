// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Photos.Data;
using Stratos.Plugin.Photos.Model;
using Stratos.Plugin.Photos.Queries;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts.Photos;

/// <summary>The behavior of the photo store and queries on every database provider (PHOTO-01).</summary>
/// <param name="database">The database of the deriving test class, with the photos tables.</param>
public abstract class PhotoStoreContract(PhotoTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a photo library can be stored (the media type 'photo') and a photo's details round-trip.</summary>
    [Fact]
    public async Task SavePhotoAsync_FullDetails_RoundTrips()
    {
        // Arrange
        var store = await database.GetPhotoAsync<IPhotoStore>(Cancel);
        var library = await SeedPhotoLibraryAsync();
        var item = await SeedItemAsync(library.Id, ItemKind.Photo, "IMG_0001");
        var photo = new PhotoDetails(item.Id, library.Id, IsVideo: false)
        {
            TakenAt = new DateTimeOffset(2024, 7, 14, 16, 5, 9, TimeSpan.Zero),
            TakenAtSource = "exif",
            CameraMake = "Apple",
            CameraModel = "iPhone 15 Pro",
            Orientation = 6,
            Width = 4032,
            Height = 3024,
            Latitude = 45.8137,
            Longitude = 15.978,
        };

        // Act
        await store.SavePhotoAsync(photo, Cancel);

        // Assert
        (await store.GetPhotoAsync(item.Id, Cancel)).Should().Be(photo);
    }

    /// <summary>
    /// Verifies the timeline (newest first, undated last, only the given libraries, paged with a total) and the albums
    /// (per folder, with counts and dates).
    /// </summary>
    [Fact]
    public async Task Queries_TwoLibraries_StayInsideTheGivenOnesInDateOrder()
    {
        // Arrange
        var store = await database.GetPhotoAsync<IPhotoStore>(Cancel);
        var queries = await database.GetPhotoAsync<IPhotoQueries>(Cancel);
        var library = await SeedPhotoLibraryAsync();
        var other = await SeedPhotoLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.PhotoAlbum, "2024 Dubrovnik");
        async Task<Guid> AddAsync(Guid libraryId, Guid? parentId, string title, DateTimeOffset? takenAt)
        {
            var item = await SeedItemAsync(libraryId, ItemKind.Photo, title, parentId);
            await store.SavePhotoAsync(new PhotoDetails(item.Id, libraryId, false) { TakenAt = takenAt, TakenAtSource = takenAt is null ? null : "exif" }, Cancel);
            return item.Id;
        }

        var older = await AddAsync(library.Id, album.Id, "older", new DateTimeOffset(2024, 7, 1, 10, 0, 0, TimeSpan.Zero));
        var newer = await AddAsync(library.Id, album.Id, "newer", new DateTimeOffset(2024, 7, 14, 10, 0, 0, TimeSpan.Zero));
        var undated = await AddAsync(library.Id, null, "undated", null);
        await AddAsync(other.Id, null, "elsewhere", new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));

        // Act
        var (all, total) = await queries.ListTimelineAsync([library.Id], 0, 10, Cancel);
        var (second, _) = await queries.ListTimelineAsync([library.Id], 1, 1, Cancel);
        var albums = await queries.ListAlbumsAsync([library.Id], Cancel);
        var (none, noneTotal) = await queries.ListTimelineAsync([], 0, 10, Cancel);

        // Assert
        all.Select(photo => photo.Id).Should().Equal(newer, older, undated);
        total.Should().Be(3);
        second.Should().ContainSingle().Which.Id.Should().Be(older);
        all[0].AlbumId.Should().Be(album.Id);
        var only = albums.Should().ContainSingle().Subject;
        only.Title.Should().Be("2024 Dubrovnik");
        only.PhotoCount.Should().Be(2);
        only.LastTakenAt.Should().Be(new DateTimeOffset(2024, 7, 14, 10, 0, 0, TimeSpan.Zero));
        none.Should().BeEmpty();
        noneTotal.Should().Be(0);
    }

    private async Task<Library> SeedPhotoLibraryAsync()
    {
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Photo);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private async Task<MediaItem> SeedItemAsync(Guid libraryId, ItemKind kind, string title, Guid? parentId = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _added, parentId).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }
}
