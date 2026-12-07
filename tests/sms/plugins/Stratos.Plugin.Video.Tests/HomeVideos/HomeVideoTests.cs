// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Images;
using Stratos.Plugin.Video.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.HomeVideos;

/// <summary>Tests the Video plugin with home-video libraries (HOMEVID-01): own kinds, folders, no extras, never a lookup.</summary>
public sealed class HomeVideoTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a file named like a film or an episode is still a home video in its folder.</summary>
    /// <param name="path">The file's path.</param>
    /// <param name="folder">The folder it is grouped under, or empty for none.</param>
    [Theory]
    [InlineData("2024 Ljeto/Alien.1979.mp4", "2024 Ljeto")]
    [InlineData("Rođendan/Show.S01E02.mkv", "Rođendan")]
    [InlineData("VID_20240714_180509.mp4", "")]
    public async Task Resolve_HomeVideosLibrary_IsAHomeVideoInItsFolder(string path, string folder)
    {
        // Act
        var resolution = await new VideoItemResolver().ResolveAsync(new ScanEntry(path, false, content: LibraryContent.HomeVideos), Cancel);

        // Assert
        var video = resolution.Should().BeOfType<ItemResolution>().Subject;
        video.Item.Kind.Should().Be(ItemKind.HomeVideo);
        video.Item.Year.Should().BeNull();
        video.Item.ExternalIds.Values.Should().BeEmpty();
        if (folder.Length == 0)
        {
            video.Item.Parent.Should().BeNull();
        }
        else
        {
            video.Item.Parent.Should().Be(new ItemIdentity(ItemKind.HomeVideoFolder, folder));
        }
    }

    /// <summary>Verifies that folders an ordinary video library treats as extras are entered in a home-video library.</summary>
    [Fact]
    public async Task Inspect_ExtrasNamedFolder_IsEntered()
    {
        // Act
        var trailers = await new VideoScanner().InspectAsync(new ScanEntry("Trailers", true, content: LibraryContent.HomeVideos), Cancel);
        var inFilms = await new VideoScanner().InspectAsync(new ScanEntry("Trailers", true, content: LibraryContent.Films), Cancel);
        var clip = await new VideoScanner().InspectAsync(new ScanEntry("Trailers/clip-trailer.mp4", false, content: LibraryContent.HomeVideos), Cancel);

        // Assert
        trailers.Should().Be(ScanDecision.Descend);
        inFilms.Should().Be(ScanDecision.Skip);
        clip.Should().Be(ScanDecision.Resolve);
    }

    /// <summary>Verifies that no metadata provider (TMDb, local or any other) is asked anything about a home video.</summary>
    [Fact]
    public async Task ImagesStage_HomeVideosLibrary_AsksNoProvider()
    {
        // Arrange
        var provider = Substitute.For<IMetadataProvider>();
        provider.Name.Returns("tmdb");
        provider.MediaType.Returns(MediaType.Video);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        var items = Substitute.For<IMediaItemRepository>();
        var stage = new VideoImagesStage(items, [provider], Substitute.For<IItemImageStore>(), Substitute.For<IImageIngestor>(), new MetadataRefreshRequests());
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/home").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Kućni videi", MediaType.Video, [root], "video", _now, content: LibraryContent.HomeVideos, ownerAccountId: Guid.CreateVersion7()).Value;
        var video = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.HomeVideo, "Alien.1979", _now, rootId: root.Id, path: "Alien.1979.mp4").Value;

        // Act
        var result = await stage.RunAsync(library, video, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await provider.DidNotReceive().GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
        provider.DidNotReceive().Supports(Arg.Any<ItemKind>());
    }
}
