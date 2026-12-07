// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Stages;
using Stratos.Plugin.Ebooks.Tests.Reading;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Ebooks.Tests.Stages;

/// <summary>Tests for <see cref="EbookMetadataStage"/>: reads through the storage provider, stores details, retitles the item.</summary>
public sealed class EbookMetadataStageTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly IEbookStore _store = Substitute.For<IEbookStore>();
    private readonly IStorageProvider _storage = Substitute.For<IStorageProvider>();
    private readonly IIdGenerator _ids = Substitute.For<IIdGenerator>();
    private readonly Library _library;

    /// <summary>Initializes a new instance of the <see cref="EbookMetadataStageTests"/> class.</summary>
    public EbookMetadataStageTests()
    {
        _library = Library.Create(Guid.CreateVersion7(), "Knjige", MediaType.Ebook, [LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, "smb://nas.example.com/books").Value], "ebooks", _now).Value;
        _storage.Kind.Returns(StorageKind.Smb);
        _ids.NewId().Returns(_ => Guid.CreateVersion7());
        _store.EnsureAuthorAsync(Arg.Any<NamedEntry>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<NamedEntry>());
        _store.EnsureSeriesAsync(Arg.Any<NamedEntry>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<NamedEntry>());
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an EPUB on a share is read through its provider, its details stored, and the item retitled from the file.</summary>
    [Fact]
    public async Task RunAsync_Epub_StoresDetailsAndRetitles()
    {
        // Arrange
        const string path = "Pratchett/colour.epub";
        var item = Book(path);
        Serve(path, TestBooks.Epub(TestBooks.Epub2Package, "content.opf"));

        // Act
        var result = await Stage().RunAsync(_library, item, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SaveBookAsync(
            Arg.Is<EbookDetails>(book => book.Format == BookFormat.Epub && book.Isbn == "0306406152" && book.AuthorIds.Count == 1 && book.Series.Count == 1 && book.Series[0].Position == "1"),
            Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(updated => updated.Title == "The Colour of Magic" && updated.Year == 1983 && updated.Path == path), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a broken file is stored with its format only and does not fail the stage (no endless retry).</summary>
    [Fact]
    public async Task RunAsync_BrokenFile_StoresFormatAndSucceeds()
    {
        // Arrange
        var item = Book("broken.pdf");
        Serve("broken.pdf", Encoding.ASCII.GetBytes("not a pdf at all"));

        // Act
        var result = await Stage().RunAsync(_library, item, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SaveBookAsync(Arg.Is<EbookDetails>(book => book.Format == BookFormat.Pdf && book.AuthorIds.Count == 0), Arg.Any<CancellationToken>());
        await _items.DidNotReceive().UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an unreachable share fails the stage so it is retried, and nothing is stored.</summary>
    [Fact]
    public async Task RunAsync_ShareOffline_IsRetried()
    {
        // Arrange
        var item = Book("away.epub");
        _storage.OpenReadAsync(Arg.Any<StorageRoot>(), "away.epub", Arg.Any<CancellationToken>()).Returns(Result.Failure<Stream>(StorageErrors.Offline("nas.example.com")));

        // Act
        var result = await Stage().RunAsync(_library, item, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        await _store.DidNotReceive().SaveBookAsync(Arg.Any<EbookDetails>(), Arg.Any<CancellationToken>());
    }

    private EbookMetadataStage Stage() => new(_items, _store, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [_storage], Substitute.For<IEventPublisher>(), _ids, TimeProvider.System);

    private MediaItem Book(string path) =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Book, Path.GetFileNameWithoutExtension(path), _now, rootId: _library.Roots[0].Id, path: path).Value;

    private void Serve(string path, byte[] bytes) =>
        _storage.OpenReadAsync(Arg.Any<StorageRoot>(), path, Arg.Any<CancellationToken>()).Returns(_ => Result.Success<Stream>(new MemoryStream(bytes)));
}
