// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Data;

/// <summary>The ebooks plugin's tables: authors, book series, and each book's details (EBK-01).</summary>
public interface IEbookStore
{
    /// <summary>Stores an author unless the library has one with the same identity key, and returns the stored one.</summary>
    /// <param name="candidate">The author to store when new.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The candidate, or the author the library already had under its key.</returns>
    Task<NamedEntry> EnsureAuthorAsync(NamedEntry candidate, CancellationToken cancellationToken = default);

    /// <summary>Gets an author.</summary>
    /// <param name="authorId">The author's ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The author, or <c>null</c>.</returns>
    Task<NamedEntry?> GetAuthorAsync(Guid authorId, CancellationToken cancellationToken = default);

    /// <summary>Lists a library's authors by sort name.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The authors.</returns>
    Task<IReadOnlyList<NamedEntry>> ListAuthorsAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Stores a book series unless the library has one with the same identity key, and returns the stored one.</summary>
    /// <param name="candidate">The series to store when new.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The candidate, or the series the library already had under its key.</returns>
    Task<NamedEntry> EnsureSeriesAsync(NamedEntry candidate, CancellationToken cancellationToken = default);

    /// <summary>Gets a book series.</summary>
    /// <param name="seriesId">The series' ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The series, or <c>null</c>.</returns>
    Task<NamedEntry?> GetSeriesAsync(Guid seriesId, CancellationToken cancellationToken = default);

    /// <summary>Stores a book's details, replacing its authors and series entries, in one transaction. The book's item must exist.</summary>
    /// <param name="book">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the details are stored.</returns>
    Task SaveBookAsync(EbookDetails book, CancellationToken cancellationToken = default);

    /// <summary>Gets a book's details.</summary>
    /// <param name="bookId">The book's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c> when none were stored.</returns>
    Task<EbookDetails?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default);

    /// <summary>Deletes a library's authors and book series that no book refers to any more.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many rows were deleted.</returns>
    Task<int> DeleteUnusedAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Saves a profile's reading position for a book.</summary>
    /// <param name="progress">The EPUB CFI or PDF percentage to save.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the position is stored.</returns>
    Task SaveReadingProgressAsync(EbookReadingProgress progress, CancellationToken cancellationToken = default);

    /// <summary>Gets a profile's reading position for one book.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="bookId">The book item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The position, or <see langword="null"/> when none is stored.</returns>
    Task<EbookReadingProgress?> GetReadingProgressAsync(Guid profileId, Guid bookId, CancellationToken cancellationToken = default);

    /// <summary>Lists unfinished reading positions for a profile, newest first.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="limit">The most positions to return, newest first.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The profile's reading positions, with completed PDFs omitted.</returns>
    Task<IReadOnlyList<EbookReadingProgress>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default);
}
