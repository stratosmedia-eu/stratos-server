// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Stages;
using Stratos.Plugin.Comics.Tests.Reading;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Comics.Tests.Stages;

/// <summary>Tests for <see cref="ComicArchiveStage"/> and <see cref="ComicCoverReader"/>.</summary>
public sealed class ComicArchiveStageTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly IComicStore _store = Substitute.For<IComicStore>();
    private readonly IStorageProvider _storage = Substitute.For<IStorageProvider>();
    private readonly Library _library;

    /// <summary>Initializes a new instance of the <see cref="ComicArchiveStageTests"/> class.</summary>
    public ComicArchiveStageTests()
    {
        _library = Library.Create(Guid.CreateVersion7(), "Stripovi", MediaType.Comic, [LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, "smb://nas.example.com/comics").Value], "comics", _now).Value;
        _storage.Kind.Returns(StorageKind.Smb);
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a manga volume on a share is read through its provider, stored right to left, and retitled from ComicInfo.</summary>
    [Fact]
    public async Task RunAsync_MangaVolume_StoresPagesAndRetitles()
    {
        // Arrange
        const string path = "One Piece/One Piece v01.cbz";
        var item = Issue(path);
        Serve(path, TestComics.Zip(("002.png", TestComics.Png), ("001.png", TestComics.Png), ("ComicInfo.xml", TestComics.Text(TestComics.MangaInfo))));

        // Act
        var result = await Stage().RunAsync(_library, item, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SaveIssueAsync(
            Arg.Is<ComicDetails>(issue => issue.Direction == ReadingDirection.Rtl && issue.Pages.Count == 2 && issue.Pages[0].EntryName == "001.png" && issue.Volume == 1
                && issue.SeriesGroup == "Epic Saga" && issue.StoryArc == "Romance Dawn"),
            Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(updated => updated.Title == "Romance Dawn" && updated.Year == 1997 && updated.IndexNumber == 1 && updated.Path == path), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a broken archive is stored without pages and does not fail the stage.</summary>
    [Fact]
    public async Task RunAsync_BrokenArchive_StoresFormatAndSucceeds()
    {
        // Arrange
        const string path = "broken.cbr";
        Serve(path, TestComics.Text("not an archive"));

        // Act
        var result = await Stage().RunAsync(_library, Issue(path), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SaveIssueAsync(Arg.Is<ComicDetails>(issue => issue.Format == ComicFormat.Cbr && issue.Pages.Count == 0), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the cover is the front-cover page, else the first page.</summary>
    [Fact]
    public async Task CoverReader_FrontCoverOrFirstPage_IsTheCover()
    {
        // Arrange
        var marked = TestComics.Zip(("a.png", [1]), ("b.png", TestComics.Png), ("ComicInfo.xml", TestComics.Text("<ComicInfo><Pages><Page Image=\"1\" Type=\"FrontCover\"/></Pages></ComicInfo>")));
        var plain = TestComics.Zip(("b.png", [2]), ("a.png", TestComics.Png));

        // Act
        var front = await new ComicCoverReader().ReadAsync(new MemoryStream(marked), "x.cbz", Cancel);
        var first = await new ComicCoverReader().ReadAsync(new MemoryStream(plain), "x.cbz", Cancel);

        // Assert
        front.Value.Should().Equal(TestComics.Png);
        first.Value.Should().Equal(TestComics.Png);
    }

    private ComicArchiveStage Stage() => new(_items, _store, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [_storage], Substitute.For<IEventPublisher>(), TimeProvider.System);

    private MediaItem Issue(string path) =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.ComicIssue, Path.GetFileNameWithoutExtension(path), _now, rootId: _library.Roots[0].Id, path: path).Value;

    private void Serve(string path, byte[] bytes) =>
        _storage.OpenReadAsync(Arg.Any<StorageRoot>(), path, Arg.Any<CancellationToken>()).Returns(_ => Result.Success<Stream>(new MemoryStream(bytes)));
}
