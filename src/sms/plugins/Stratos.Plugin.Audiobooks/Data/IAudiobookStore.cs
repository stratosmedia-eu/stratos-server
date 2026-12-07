// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Data;

/// <summary>The audiobook plugin's tables: people, book series, and each book's details and timeline (ABK-01).</summary>
public interface IAudiobookStore
{
    /// <summary>Stores a person unless the library has one with the same identity key, and returns the stored one.</summary>
    /// <param name="candidate">The person to store when new.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The candidate, or the person the library already had under its key.</returns>
    Task<BookPerson> EnsurePersonAsync(BookPerson candidate, CancellationToken cancellationToken = default);

    /// <summary>Gets a person.</summary>
    /// <param name="personId">The person's ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The person, or <c>null</c>.</returns>
    Task<BookPerson?> GetPersonAsync(Guid personId, CancellationToken cancellationToken = default);

    /// <summary>Lists a library's people (authors and narrators alike) by sort name.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The people.</returns>
    Task<IReadOnlyList<BookPerson>> ListPeopleAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Stores a book series unless the library has one with the same identity key, and returns the stored one.</summary>
    /// <param name="candidate">The series to store when new.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The candidate, or the series the library already had under its key.</returns>
    Task<BookSeries> EnsureSeriesAsync(BookSeries candidate, CancellationToken cancellationToken = default);

    /// <summary>Gets a book series.</summary>
    /// <param name="seriesId">The series' ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The series, or <c>null</c>.</returns>
    Task<BookSeries?> GetSeriesAsync(Guid seriesId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a book's details, replacing its credits, series entries, files, and chapters, in one transaction. The
    /// book's item must exist.
    /// </summary>
    /// <param name="book">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the details are stored.</returns>
    Task SaveBookAsync(AudiobookDetails book, CancellationToken cancellationToken = default);

    /// <summary>Gets a book's details.</summary>
    /// <param name="bookId">The book's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c> when none were stored.</returns>
    Task<AudiobookDetails?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default);

    /// <summary>Deletes a library's people and book series that no book refers to any more.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many rows were deleted.</returns>
    Task<int> DeleteUnusedAsync(Guid libraryId, CancellationToken cancellationToken = default);
}
