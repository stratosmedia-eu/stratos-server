// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Stages;
using Stratos.Plugin.Music.Tests.Metadata.MusicBrainz;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Tests.Stages;

/// <summary>Tests for the order of covers in <see cref="MusicImagesStage"/>: embedded, folder file, Cover Art Archive.</summary>
public sealed class MusicImagesStageTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that without an embedded picture and a cover file the album gets the archive's front cover of its release.</summary>
    [Fact]
    public async Task RunAsync_NoEmbeddedNoFile_TakesTheCoverArtArchive()
    {
        // Arrange
        var (library, track, albumId, root) = World();
        var release = Guid.CreateVersion7();
        var ingestor = Substitute.For<IImageIngestor>();
        ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Embedded, root, track.Path!, Arg.Any<CancellationToken>()).Returns(Result.Failure<ItemImage>(ImageErrors.NotFound));
        var archived = new ItemImage(albumId, ImageType.Primary, 0, ImageSource.Remote, null, "https://coverartarchive.org/x", "tag", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 500, 500, _now);
        ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Remote, null, $"https://coverartarchive.org/release/{release:D}/front-500", Arg.Any<CancellationToken>()).Returns(archived);
        var storage = Substitute.For<IStorageProvider>();
        storage.Kind.Returns(StorageKind.Local);
        storage.ListAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>([new StorageEntry("Album/notes.txt", false, 10, _now)]));
        var store = Substitute.For<IMusicStore>();
        store.GetAlbumAsync(albumId, Arg.Any<CancellationToken>()).Returns(new AlbumDetails(albumId, library.Id, "k", "Artist") { MusicBrainzReleaseId = release });
        var images = Substitute.For<IItemImageStore>();
        using var musicBrainz = MusicBrainzTestHost.Create(new Dictionary<string, string?> { ["CoverArtUrl"] = "https://coverartarchive.org/" });
        var stage = new MusicImagesStage(images, ingestor, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [storage], store, musicBrainz.Client);

        // Act
        var result = await stage.RunAsync(library, track, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await images.Received(1).ReplaceAsync(albumId, Arg.Is<IReadOnlyList<ItemImage>>(list => list.Single() == archived), Cancel);
        musicBrainz.Handler.Requests.Should().BeEmpty("the archive is fetched by the image ingestor, not the MusicBrainz client");
    }

    /// <summary>Verifies that a cover file in the album folder above a disc folder is taken before the archive.</summary>
    [Fact]
    public async Task RunAsync_CoverInAlbumFolderAboveDisc_TakesTheFile()
    {
        // Arrange
        var (library, track, albumId, root) = World("Album/CD1/01.flac");
        var ingestor = Substitute.For<IImageIngestor>();
        ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Embedded, root, track.Path!, Arg.Any<CancellationToken>()).Returns(Result.Failure<ItemImage>(ImageErrors.NotFound));
        var local = new ItemImage(albumId, ImageType.Primary, 0, ImageSource.Local, root, "Album/Folder.JPG", "tag", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 300, 300, _now);
        ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Local, root, "Album/Folder.JPG", Arg.Any<CancellationToken>()).Returns(local);
        var storage = Substitute.For<IStorageProvider>();
        storage.Kind.Returns(StorageKind.Local);
        storage.ListAsync(Arg.Any<StorageRoot>(), "Album/CD1", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<StorageEntry>>([]));
        storage.ListAsync(Arg.Any<StorageRoot>(), "Album", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<StorageEntry>>(
            [new StorageEntry("Album/back.jpg", false, 10, _now), new StorageEntry("Album/Folder.JPG", false, 10, _now)]));
        var images = Substitute.For<IItemImageStore>();
        using var musicBrainz = MusicBrainzTestHost.Create();
        var stage = new MusicImagesStage(images, ingestor, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [storage], Substitute.For<IMusicStore>(), musicBrainz.Client);

        // Act
        await stage.RunAsync(library, track, Cancel);

        // Assert
        await images.Received(1).ReplaceAsync(albumId, Arg.Is<IReadOnlyList<ItemImage>>(list => list.Single() == local), Cancel);
        await ingestor.DidNotReceive().IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Remote, Arg.Any<Guid?>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static (Library Library, MediaItem Track, Guid AlbumId, Guid RootId) World(string path = "Album/01.flac")
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/music").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Music", MediaType.Music, [root], "music", _now).Value;
        var albumId = Guid.CreateVersion7();
        var track = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Track, "Song", _now, albumId, rootId: root.Id, path: path).Value;
        return (library, track, albumId, root.Id);
    }
}
