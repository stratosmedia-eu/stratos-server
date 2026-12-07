// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.Plugin.Audiobooks.Data;
using Stratos.Plugin.Audiobooks.Model;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts.Audiobooks;

/// <summary>
/// The behavior <see cref="IAudiobookStore"/> must have on every database provider (ABK-01): the schema holds a single
/// M4B with its chapters and a folder of MP3 files as one timeline. Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class, with the audiobook tables.</param>
public abstract class AudiobookStoreContract(AudiobookTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a person is stored once per library, whatever the spelling of the credit.</summary>
    [Fact]
    public async Task EnsurePersonAsync_SameNameTwice_StoresOnePerson()
    {
        // Arrange
        var store = await database.GetAudiobookStoreAsync(Cancel);
        var library = await SeedAudiobookLibraryAsync();
        var other = await SeedAudiobookLibraryAsync();
        var first = BookPerson.FromName(Guid.CreateVersion7(), library.Id, "Frank Herbert", _added, "Herbert, Frank");

        // Act
        var stored = await store.EnsurePersonAsync(first, Cancel);
        var again = await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), library.Id, " frank  HERBERT", _added), Cancel);
        var elsewhere = await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), other.Id, "Frank Herbert", _added), Cancel);

        // Assert
        stored.Should().Be(first);
        again.Should().Be(first);
        elsewhere.Id.Should().NotBe(first.Id);
        (await store.GetPersonAsync(first.Id, Cancel)).Should().Be(first);
        (await store.ListPeopleAsync(library.Id, Cancel)).Should().ContainSingle();
    }

    /// <summary>Verifies that a library's people come in sort-name order, linguistic for letters outside ASCII.</summary>
    [Fact]
    public async Task ListPeopleAsync_SeveralPeople_ComeInSortNameOrder()
    {
        // Arrange
        var store = await database.GetAudiobookStoreAsync(Cancel);
        var library = await SeedAudiobookLibraryAsync();
        foreach (var (name, sortName) in new[] { ("Ivana Brlić-Mažuranić", "Brlić-Mažuranić, Ivana"), ("Zoran Žmirić", "Žmirić, Zoran"), ("Ray Porter", "Porter, Ray"), ("Ivo Andrić", "Andrić, Ivo") })
        {
            await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), library.Id, name, _added, sortName), Cancel);
        }

        // Act
        var people = await store.ListPeopleAsync(library.Id, Cancel);

        // Assert
        people.Select(person => person.SortName).Should().Equal("Andrić, Ivo", "Brlić-Mažuranić, Ivana", "Porter, Ray", "Žmirić, Zoran");
    }

    /// <summary>Verifies that a single M4B with chapters, authors, narrators, and a series position round-trips.</summary>
    [Fact]
    public async Task SaveBookAsync_SingleM4bWithChapters_RoundTrips()
    {
        // Arrange
        var store = await database.GetAudiobookStoreAsync(Cancel);
        var library = await SeedAudiobookLibraryAsync();
        var item = await SeedBookAsync(library, "Project Hail Mary");
        var author = await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), library.Id, "Andy Weir", _added), Cancel);
        var narrator = await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), library.Id, "Ray Porter", _added), Cancel);
        var series = await store.EnsureSeriesAsync(BookSeries.FromName(Guid.CreateVersion7(), library.Id, "Standalone Tales", _added), Cancel);
        var book = AudiobookDetails.Create(item.Id, library.Id, [new BookFile(null, 58_000_000)], [new BookChapter("Chapter 1", 0, 1_200_000), new BookChapter("Chapter 2", 1_200_000, 58_000_000)]).Value
            .WithPublishedDate("2021-05-04").Value with
        {
            Subtitle = "A Novel",
            Publisher = "Audible Studios",
            Language = "en",
            IsAbridged = false,
            AuthorIds = [author.Id],
            NarratorIds = [narrator.Id],
            Series = [new BookSeriesEntry(series.Id, "1.5")],
        };

        // Act
        await store.SaveBookAsync(book, Cancel);
        var stored = await store.GetBookAsync(item.Id, Cancel);

        // Assert
        var saved = stored.Should().BeOfType<AudiobookDetails>().Subject;
        saved.Subtitle.Should().Be("A Novel");
        saved.Publisher.Should().Be("Audible Studios");
        saved.PublishedDate.Should().Be("2021-05-04");
        saved.Language.Should().Be("en");
        saved.IsAbridged.Should().BeFalse();
        saved.AuthorIds.Should().Equal(author.Id);
        saved.NarratorIds.Should().Equal(narrator.Id);
        saved.Series.Should().Equal(new BookSeriesEntry(series.Id, "1.5"));
        saved.Files.Should().Equal(new BookFile(null, 58_000_000));
        saved.Chapters.Should().Equal(book.Chapters);
        (await store.GetSeriesAsync(series.Id, Cancel)).Should().Be(series);
    }

    /// <summary>
    /// Verifies that a folder of MP3 files is one book: the item's own file and its parts in playing order, with a
    /// chapter that crosses a file boundary; saving again replaces the timeline.
    /// </summary>
    [Fact]
    public async Task SaveBookAsync_FolderOfMp3Files_KeepsPlayingOrderAndReplaces()
    {
        // Arrange
        var store = await database.GetAudiobookStoreAsync(Cancel);
        var library = await SeedAudiobookLibraryAsync();
        var item = await SeedBookAsync(library, "Dune", "Frank Herbert/Dune/02.mp3");
        var first = await SeedPartAsync(library, item, "Frank Herbert/Dune/01.mp3", 1);
        var third = await SeedPartAsync(library, item, "Frank Herbert/Dune/03.mp3", 3);
        BookFile[] files = [new(first.Id, 600_000), new(null, 700_000), new(third.Id, 650_000)];
        var book = AudiobookDetails.Create(item.Id, library.Id, files, [new BookChapter("Book One", 0, 900_000), new BookChapter("Book Two", 900_000, 1_950_000)]).Value;

        // Act
        await store.SaveBookAsync(book, Cancel);
        var stored = await store.GetBookAsync(item.Id, Cancel);
        await store.SaveBookAsync(book.WithTimeline([new BookFile(first.Id, 600_000), new BookFile(null, 700_000)], []).Value, Cancel);
        var replaced = await store.GetBookAsync(item.Id, Cancel);

        // Assert
        var saved = stored.Should().BeOfType<AudiobookDetails>().Subject;
        saved.Files.Should().Equal(files);
        saved.DurationMs.Should().Be(1_950_000);
        saved.GetFileStartMs(2).Should().Be(1_300_000);
        saved.Chapters.Should().HaveCount(2);
        var again = replaced.Should().BeOfType<AudiobookDetails>().Subject;
        again.Files.Should().HaveCount(2);
        again.Chapters.Should().BeEmpty();
    }

    /// <summary>Verifies that the details go with the book's item, and people and series nobody refers to can be removed.</summary>
    [Fact]
    public async Task DeleteUnusedAsync_ItemDeleted_RemovesItsDetailsAndOrphans()
    {
        // Arrange
        var store = await database.GetAudiobookStoreAsync(Cancel);
        var library = await SeedAudiobookLibraryAsync();
        var item = await SeedBookAsync(library, "Short Story");
        var author = await store.EnsurePersonAsync(BookPerson.FromName(Guid.CreateVersion7(), library.Id, "Anonymous", _added), Cancel);
        var series = await store.EnsureSeriesAsync(BookSeries.FromName(Guid.CreateVersion7(), library.Id, "Anthology", _added), Cancel);
        await store.SaveBookAsync(AudiobookDetails.Create(item.Id, library.Id, [new BookFile(null, 1_000)], []).Value with
        {
            AuthorIds = [author.Id],
            Series = [new BookSeriesEntry(series.Id, null)],
        }, Cancel);

        // Act
        (await store.DeleteUnusedAsync(library.Id, Cancel)).Should().Be(0);
        (await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel)).Should().BeTrue();
        var deleted = await store.DeleteUnusedAsync(library.Id, Cancel);

        // Assert
        deleted.Should().Be(2);
        (await store.GetBookAsync(item.Id, Cancel)).Should().BeNull();
        (await store.ListPeopleAsync(library.Id, Cancel)).Should().BeEmpty();
    }

    private async Task<Library> SeedAudiobookLibraryAsync()
    {
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Audiobook);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private async Task<MediaItem> SeedBookAsync(Library library, string title, string? path = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Audiobook, title, _added, rootId: library.Roots[0].Id, path: path ?? $"{title}.m4b").Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }

    private async Task<ItemPart> SeedPartAsync(Library library, MediaItem item, string path, int partNumber)
    {
        var part = new ItemPart(Guid.CreateVersion7(), item.Id, library.Roots[0].Id, path, partNumber, null, 1_000, _added);
        await (await GetAsync<IScanStore>()).AddPartAsync(part, Cancel);
        return part;
    }
}
