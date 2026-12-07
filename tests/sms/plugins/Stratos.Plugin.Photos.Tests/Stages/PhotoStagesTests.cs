// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Photos.Data;
using Stratos.Plugin.Photos.Model;
using Stratos.Plugin.Photos.Stages;
using Stratos.Plugin.Photos.Tests.Reading;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Photos.Tests.Stages;

/// <summary>Tests for <see cref="PhotoMetadataStage"/> and <see cref="PhotoThumbnailReader"/>.</summary>
public sealed class PhotoStagesTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly IPhotoStore _store = Substitute.For<IPhotoStore>();
    private readonly IStorageProvider _storage = Substitute.For<IStorageProvider>();
    private readonly Library _library;

    /// <summary>Initializes a new instance of the <see cref="PhotoStagesTests"/> class.</summary>
    public PhotoStagesTests()
    {
        _library = Library.Create(Guid.CreateVersion7(), "Fotografije", MediaType.Photo, [LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, "smb://nas.example.com/photos").Value], "photos", _now).Value;
        _storage.Kind.Returns(StorageKind.Smb);
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a JPEG on a share is read through its provider: date taken with its offset, camera, place, and the year on the item.</summary>
    [Fact]
    public async Task RunAsync_JpegWithExif_StoresDetailsAndYear()
    {
        // Arrange
        const string path = "2024 Dubrovnik/IMG_0001.jpg";
        _storage.OpenReadAsync(Arg.Any<StorageRoot>(), path, Arg.Any<CancellationToken>()).Returns(_ => Result.Success<Stream>(new MemoryStream(TestPhotos.Jpeg(TestPhotos.Exif()))));

        // Act
        var result = await Stage().RunAsync(_library, Photo(path), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SavePhotoAsync(
            Arg.Is<PhotoDetails>(photo => photo.TakenAt == new DateTimeOffset(2024, 7, 14, 16, 5, 9, TimeSpan.Zero) && photo.TakenAtSource == "exif"
                && photo.CameraModel == "iPhone 15 Pro" && photo.Latitude != null && !photo.IsVideo),
            Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(item => item.Year == 2024 && item.Path == path), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a video (no EXIF read) takes the file's time as its date.</summary>
    [Fact]
    public async Task RunAsync_Video_TakesTheFileTime()
    {
        // Arrange
        const string path = "clip.mov";
        var modified = new DateTimeOffset(2023, 12, 24, 20, 0, 0, TimeSpan.Zero);
        _storage.StatAsync(Arg.Any<StorageRoot>(), path, Arg.Any<CancellationToken>()).Returns(new StorageEntry(path, false, 1000, modified));

        // Act
        var result = await Stage().RunAsync(_library, Photo(path), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SavePhotoAsync(Arg.Is<PhotoDetails>(photo => photo.IsVideo && photo.TakenAt == modified && photo.TakenAtSource == "file"), Arg.Any<CancellationToken>());
        await _storage.DidNotReceive().OpenReadAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a JPEG is its own thumbnail source and a HEIC gives its EXIF thumbnail.</summary>
    [Fact]
    public async Task ThumbnailReader_JpegAndHeic_GivePictures()
    {
        // Arrange
        var jpeg = TestPhotos.Jpeg(TestPhotos.Exif());
        var heic = TestPhotos.Heic(TestPhotos.Exif());

        // Act
        var fromJpeg = await new PhotoThumbnailReader().ReadAsync(new MemoryStream(jpeg), "a.jpg", Cancel);
        var fromHeic = await new PhotoThumbnailReader().ReadAsync(new MemoryStream(heic), "a.heic", Cancel);
        var withoutThumbnail = await new PhotoThumbnailReader().ReadAsync(new MemoryStream(TestPhotos.Heic(TestPhotos.Exif(withThumbnail: false))), "a.heic", Cancel);

        // Assert
        fromJpeg.Value.Should().Equal(jpeg);
        fromHeic.Value.Should().Equal(TestPhotos.ThumbnailJpeg);
        withoutThumbnail.IsFailure.Should().BeTrue();
    }

    private PhotoMetadataStage Stage() => new(_items, _store, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [_storage]);

    private MediaItem Photo(string path) =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Photo, Path.GetFileNameWithoutExtension(path), _now, rootId: _library.Roots[0].Id, path: path).Value;
}
