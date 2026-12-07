// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Video.Images;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.Images;

/// <summary>Verifies that the images stage removes an item's refresh mark on every outcome (GAPS #101 review R1).</summary>
public sealed class VideoImagesRefreshMarkTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a refreshed movie whose lookup finds no match loses its mark and the stage succeeds.</summary>
    [Fact]
    public async Task RunAsync_RefreshedMovieWithNoMatch_ClearsTheMark()
    {
        // Arrange
        var provider = Substitute.For<IMetadataProvider>();
        provider.Name.Returns("tmdb");
        provider.MediaType.Returns(MediaType.Video);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        provider.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.NotFound());
        var refresh = new MetadataRefreshRequests();
        var (stage, library, movie) = Create([provider], refresh);
        refresh.Request([movie.Id]);

        // Act
        var result = await stage.RunAsync(library, movie, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        refresh.IsRequested(movie.Id).Should().BeFalse();
    }

    /// <summary>Verifies that a refreshed movie whose share is offline loses its mark too, so the next scan does not repeat it for nothing.</summary>
    [Fact]
    public async Task RunAsync_RefreshedMovieWithUnavailableShare_ClearsTheMark()
    {
        // Arrange
        var local = Substitute.For<IMetadataProvider>();
        local.Name.Returns("local");
        local.MediaType.Returns(MediaType.Video);
        local.Supports(Arg.Any<ItemKind>()).Returns(true);
        local.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.Unavailable("The share is offline."));
        var refresh = new MetadataRefreshRequests();
        var (stage, library, movie) = Create([local], refresh);
        refresh.Request([movie.Id]);

        // Act
        var result = await stage.RunAsync(library, movie, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        refresh.IsRequested(movie.Id).Should().BeFalse();
    }

    private static (VideoImagesStage Stage, Library Library, MediaItem Movie) Create(IEnumerable<IMetadataProvider> providers, MetadataRefreshRequests refresh)
    {
        var items = Substitute.For<IMediaItemRepository>();
        var stage = new VideoImagesStage(items, providers, Substitute.For<IItemImageStore>(), Substitute.For<IImageIngestor>(), refresh);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/movies").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], "video", _now, content: LibraryContent.Films).Value;
        var movie = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Dr. No", _now, rootId: root.Id, path: "Dr.No.1962.mkv").Value;
        return (stage, library, movie);
    }
}
