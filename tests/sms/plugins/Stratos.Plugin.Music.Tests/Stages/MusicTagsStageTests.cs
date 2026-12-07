// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Stages;
using Stratos.Plugin.Music.Tags;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Tests.Stages;

/// <summary>Tests for the edges of <see cref="MusicTagsStage"/>; the whole path is MusicLibraryScanTests in the host's tests.</summary>
public sealed class MusicTagsStageTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an unreachable share fails the stage (so the track is retried) and stores nothing.</summary>
    [Fact]
    public async Task RunAsync_ShareOffline_FailsForRetryAndStoresNothing()
    {
        // Arrange
        var (library, track) = Library(MediaType.Music);
        var provider = Substitute.For<IStorageProvider>();
        provider.Kind.Returns(StorageKind.Smb);
        provider.OpenReadAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<Stream>(StorageErrors.Offline("The NAS is asleep.")));
        var store = Substitute.For<IMusicStore>();
        var stage = Stage(provider, store);

        // Act
        var result = await stage.RunAsync(library, track, Cancel);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
        await store.ReceivedWithAnyArgs(0).FindAlbumAsync(default, default!, Cancel);
    }

    /// <summary>Verifies that the stage leaves other media types and non-track items alone.</summary>
    [Fact]
    public async Task RunAsync_VideoLibraryOrAlbumItem_DoesNothing()
    {
        // Arrange
        var (video, film) = Library(MediaType.Video);
        var (music, _) = Library(MediaType.Music);
        var album = MediaItem.Create(Guid.CreateVersion7(), music.Id, ItemKind.Album, "Arrival", _now).Value;
        var provider = Substitute.For<IStorageProvider>();
        var stage = Stage(provider, Substitute.For<IMusicStore>());

        // Act
        var onVideo = await stage.RunAsync(video, film, Cancel);
        var onAlbum = await stage.RunAsync(music, album, Cancel);

        // Assert
        (onVideo.IsSuccess, onAlbum.IsSuccess).Should().Be((true, true));
        await provider.ReceivedWithAnyArgs(0).OpenReadAsync(default!, default!, Cancel);
    }

    private static MusicTagsStage Stage(IStorageProvider provider, IMusicStore store) => new(
        Substitute.For<IMediaItemRepository>(),
        store,
        new TagLibTagReader(),
        new StorageRootResolver(Substitute.For<IStorageCredentialStore>()),
        [provider],
        Substitute.For<IEventPublisher>(),
        Substitute.For<IIdGenerator>(),
        TimeProvider.System);

    private static (Library Library, MediaItem Track) Library(MediaType mediaType)
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, "smb://nas/music").Value;
        var library = Stratos.Core.Libraries.Library.Create(Guid.CreateVersion7(), "Music", mediaType, [root], "music", _now, content: mediaType == MediaType.Video ? Stratos.Sdk.Libraries.LibraryContent.Films : null).Value;
        var track = MediaItem.Create(Guid.CreateVersion7(), library.Id, mediaType == MediaType.Music ? ItemKind.Track : ItemKind.Movie, "Song", _now, rootId: root.Id, path: "Artist/Album/01.flac").Value;
        return (library, track);
    }
}
