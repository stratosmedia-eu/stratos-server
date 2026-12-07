// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts.Ebooks;

/// <summary>The behavior <see cref="IEbookStore"/> must have on every database provider (EBK-01).</summary>
/// <param name="database">The database of the deriving test class, with the ebook tables.</param>
public abstract class EbookStoreContract(EbookTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an author is stored once per library whatever the spelling, and authors sort linguistically.</summary>
    [Fact]
    public async Task EnsureAuthorAsync_SpellingsAndOrder_OnePerLibraryInSortOrder()
    {
        // Arrange
        var store = await database.GetEbookStoreAsync(Cancel);
        var library = await SeedEbookLibraryAsync();
        var first = await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Ivo Andrić", _added, "Andrić, Ivo"), Cancel);

        // Act
        var again = await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "ivo  andrić", _added), Cancel);
        await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Miroslav Krleža", _added, "Krleža, Miroslav"), Cancel);
        await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Antun Gustav Matoš", _added, "Matoš, Antun Gustav"), Cancel);
        await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "August Šenoa", _added, "Šenoa, August"), Cancel);

        // Assert
        again.Should().Be(first);
        (await store.GetAuthorAsync(first.Id, Cancel)).Should().Be(first);
        (await store.ListAuthorsAsync(library.Id, Cancel)).Select(author => author.SortName)
            .Should().Equal("Andrić, Ivo", "Krleža, Miroslav", "Matoš, Antun Gustav", "Šenoa, August");
    }

    /// <summary>Verifies that a book's details, authors in order, and series round-trip, and saving again replaces them.</summary>
    [Fact]
    public async Task SaveBookAsync_FullDetails_RoundTripsAndReplaces()
    {
        // Arrange
        var store = await database.GetEbookStoreAsync(Cancel);
        var library = await SeedEbookLibraryAsync();
        var item = await SeedBookAsync(library.Id, "Good Omens");
        var pratchett = await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Terry Pratchett", _added), Cancel);
        var gaiman = await store.EnsureAuthorAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Neil Gaiman", _added), Cancel);
        var series = await store.EnsureSeriesAsync(NamedEntry.FromName(Guid.CreateVersion7(), library.Id, "Standalones", _added), Cancel);
        var book = new EbookDetails(item.Id, library.Id, BookFormat.Epub)
        {
            Subtitle = "The Nice and Accurate Prophecies",
            Publisher = "Gollancz",
            PublishedDate = "1990-05",
            Language = "en",
            Isbn = "080442957X",
            Description = "The world ends on a Saturday.",
            PageCount = 288,
            AuthorIds = [gaiman.Id, pratchett.Id],
            Series = [new BookSeriesEntry(series.Id, "2.5")],
        };

        // Act
        await store.SaveBookAsync(book, Cancel);
        var stored = await store.GetBookAsync(item.Id, Cancel);
        await store.SaveBookAsync(book with { Format = BookFormat.Pdf, AuthorIds = [pratchett.Id], Series = [] }, Cancel);
        var replaced = await store.GetBookAsync(item.Id, Cancel);
        var deleted = await store.DeleteUnusedAsync(library.Id, Cancel);

        // Assert
        var saved = stored.Should().BeOfType<EbookDetails>().Subject;
        saved.Should().BeEquivalentTo(book);
        saved.AuthorIds.Should().Equal(gaiman.Id, pratchett.Id);
        var again = replaced.Should().BeOfType<EbookDetails>().Subject;
        again.Format.Should().Be(BookFormat.Pdf);
        again.AuthorIds.Should().Equal(pratchett.Id);
        again.Series.Should().BeEmpty();
        deleted.Should().Be(2, "Gaiman and the series are no longer referred to");
        (await store.GetSeriesAsync(series.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that the details go with the book's item.</summary>
    [Fact]
    public async Task GetBookAsync_ItemDeleted_ReturnsNull()
    {
        // Arrange
        var store = await database.GetEbookStoreAsync(Cancel);
        var library = await SeedEbookLibraryAsync();
        var item = await SeedBookAsync(library.Id, "Gone");
        await store.SaveBookAsync(new EbookDetails(item.Id, library.Id, BookFormat.Pdf), Cancel);

        // Act
        (await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel)).Should().BeTrue();

        // Assert
        (await store.GetBookAsync(item.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies reading positions are profile-scoped, upserted, and completed PDFs leave Continue reading.</summary>
    [Fact]
    public async Task ReadingProgressAsync_IsProfileScopedAndOmitsCompletedPdf()
    {
        // Arrange
        var store = await database.GetEbookStoreAsync(Cancel);
        var library = await SeedEbookLibraryAsync();
        var epub = await SeedBookAsync(library.Id, "EPUB");
        var pdf = await SeedBookAsync(library.Id, "PDF");
        await store.SaveBookAsync(new EbookDetails(epub.Id, library.Id, BookFormat.Epub), Cancel);
        await store.SaveBookAsync(new EbookDetails(pdf.Id, library.Id, BookFormat.Pdf), Cancel);
        var profileId = (await SeedAccountAsync()).Profiles[0].Id;
        var otherProfileId = (await SeedAccountAsync()).Profiles[0].Id;
        var epubProgress = new EbookReadingProgress(profileId, epub.Id, "epubcfi(/6/4[chapter]!/4/2/2:10)", 12.5m, _added.AddMinutes(1));
        var pdfProgress = new EbookReadingProgress(profileId, pdf.Id, null, 42.5m, _added.AddMinutes(2));

        // Act
        await store.SaveReadingProgressAsync(epubProgress, Cancel);
        await store.SaveReadingProgressAsync(pdfProgress, Cancel);
        var replaced = pdfProgress with { Percentage = 76.25m, UpdatedAt = _added.AddMinutes(3) };
        await store.SaveReadingProgressAsync(replaced, Cancel);

        // Assert
        (await store.GetReadingProgressAsync(profileId, epub.Id, Cancel)).Should().Be(epubProgress);
        (await store.GetReadingProgressAsync(profileId, pdf.Id, Cancel)).Should().Be(replaced);
        (await store.GetReadingProgressAsync(otherProfileId, epub.Id, Cancel)).Should().BeNull();
        (await store.ListContinueReadingAsync(profileId, 10, Cancel)).Should().Equal(replaced, epubProgress);

        var completed = replaced with { Percentage = 100m, UpdatedAt = _added.AddMinutes(4) };
        await store.SaveReadingProgressAsync(completed, Cancel);
        (await store.ListContinueReadingAsync(profileId, 10, Cancel)).Should().ContainSingle().Which.Should().Be(epubProgress);

        (await (await GetAsync<IMediaItemRepository>()).DeleteAsync(epub.Id, Cancel)).Should().BeTrue();
        (await store.GetReadingProgressAsync(profileId, epub.Id, Cancel)).Should().BeNull();
    }

    private async Task<Library> SeedEbookLibraryAsync()
    {
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Ebook);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private async Task<MediaItem> SeedBookAsync(Guid libraryId, string title)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, ItemKind.Book, title, _added).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }
}
