// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Probing;
using Stratos.Plugin.Audiobooks.Data;
using Stratos.Plugin.Audiobooks.Enrichment;
using Stratos.Plugin.Audiobooks.Model;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Audiobooks.Tests.Enrichment;

/// <summary>Book timeline assembly from real ID3 fixtures and storage-provider reads, without a device or FFmpeg.</summary>
public sealed class AudiobookMetadataStageTests
{
    /// <summary>The main file may sort after another part; both chapters and file references follow playing order.</summary>
    [Fact]
    public async Task RunAsync_MultipleFiles_StoresOrderedFilesAndOffsetChapters()
    {
        var now = new DateTimeOffset(2026, 10, 23, 19, 0, 0, TimeSpan.Zero);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/fixture").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Books", MediaType.Audiobook, [root], "audiobooks", now).Value;
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Audiobook, "Book", now,
            rootId: root.Id, path: "Author/Series/Book/10.mp3").Value;
        var part = Guid.CreateVersion7();
        var scan = Substitute.For<IScanStore>();
        scan.ListFilesAsync(root.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ScannedFile>>([
            new(item.Id, "Author/Series/Book/10.mp3", 100, now, null), new(item.Id, "Author/Series/Book/2.mp3", 100, now, null, part)]));
        var inputs = Substitute.For<IMediaInputResolver>();
        inputs.ResolveAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Result.Success<MediaInputLease>(new MediaInputLease(MediaInput.FromFile("/fixture/book.mp3")))));
        var probe = Substitute.For<IMediaProber>();
        probe.ProbeAsync(Arg.Any<MediaInput>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success<MediaInfo>(new MediaInfo("mp3", 2000, null, [], []))));
        var storage = Substitute.For<IStorageProvider>();
        storage.Kind.Returns(StorageKind.Local);
        storage.OpenReadAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Result.Success<Stream>(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "chapters.mp3")))));
        var books = Substitute.For<IAudiobookStore>();
        books.EnsurePersonAsync(Arg.Any<BookPerson>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult(call.Arg<BookPerson>()));
        books.EnsureSeriesAsync(Arg.Any<BookSeries>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult(call.Arg<BookSeries>()));
        AudiobookDetails? saved = null;
        books.SaveBookAsync(Arg.Any<AudiobookDetails>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            saved = call.Arg<AudiobookDetails>();
            return Task.CompletedTask;
        });
        var items = Substitute.For<IMediaItemRepository>();
        items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var stage = new AudiobookMetadataStage(probe, inputs, items, scan, books, new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [storage], ids, Substitute.For<IEventPublisher>(), TimeProvider.System);

        var result = await stage.RunAsync(library, item, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        saved.Should().NotBeNull();
        saved.Files.Should().Equal(new BookFile(part, 2000), new BookFile(null, 2000));
        saved.Chapters.Should().Equal(new BookChapter("Opening", 0, 1000), new BookChapter("Closing", 1000, 2000),
            new BookChapter("Opening", 2000, 3000), new BookChapter("Closing", 3000, 4000));
        saved.AuthorIds.Should().ContainSingle();
        saved.NarratorIds.Should().ContainSingle();
        saved.Series.Should().ContainSingle();
        await items.Received(1).UpdateAsync(Arg.Is<MediaItem>(book => book.DurationMs == 4000 && book.Title == "Book"), Arg.Any<CancellationToken>());
    }
}
