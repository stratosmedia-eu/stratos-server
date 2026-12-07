// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Data;

/// <summary>The audiobook store on either database: the Dapper calls are shared, the statements come from <see cref="AudiobookSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class AudiobookStore(IDbConnectionFactory db, AudiobookSql sql) : IAudiobookStore
{
    private const string AuthorRole = "author";
    private const string NarratorRole = "narrator";

    /// <inheritdoc/>
    public Task<BookPerson> EnsurePersonAsync(BookPerson candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return EnsureNamedAsync(sql.InsertPersonIfNew, sql.SelectPersonByKey, candidate, candidate.LibraryId, candidate.IdentityKey, ToPerson, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<BookPerson?> GetPersonAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<NamedRow>(new CommandDefinition(sql.SelectPerson, new { Id = personId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : ToPerson(row);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BookPerson>> ListPeopleAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<NamedRow>(new CommandDefinition(sql.SelectPeople, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(ToPerson)];
    }

    /// <inheritdoc/>
    public Task<BookSeries> EnsureSeriesAsync(BookSeries candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return EnsureNamedAsync(sql.InsertSeriesIfNew, sql.SelectSeriesByKey, candidate, candidate.LibraryId, candidate.IdentityKey, ToSeries, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<BookSeries?> GetSeriesAsync(Guid seriesId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<NamedRow>(new CommandDefinition(sql.SelectSeries, new { Id = seriesId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : ToSeries(row);
    }

    /// <inheritdoc/>
    public async Task SaveBookAsync(AudiobookDetails book, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(book);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.UpsertBook, new
        {
            book.BookId,
            book.LibraryId,
            Subtitle = BookText.Clean(book.Subtitle),
            Publisher = BookText.Clean(book.Publisher),
            book.PublishedDate,
            Language = BookText.Clean(book.Language),
            book.IsAbridged,
        }, cancellationToken).ConfigureAwait(false);

        var key = new { Id = book.BookId };
        await ExecuteAsync(connection, transaction, sql.DeleteBookPeople, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertBookPerson,
            Credits(book.BookId, book.AuthorIds, AuthorRole).Concat(Credits(book.BookId, book.NarratorIds, NarratorRole)).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeleteBookSeries, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertBookSeries,
            book.Series.DistinctBy(entry => entry.SeriesId).Select(entry => new { book.BookId, entry.SeriesId, Position = BookText.Clean(entry.Position) }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeleteFiles, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertFile,
            book.Files.Select((file, position) => new { book.BookId, Position = position, file.PartId, file.DurationMs }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeleteChapters, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertChapter,
            book.Chapters.Select((chapter, position) => new { book.BookId, Position = position, Title = BookText.Clean(chapter.Title), chapter.StartMs, chapter.EndMs }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<AudiobookDetails?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { Id = bookId };
        var row = await connection.QuerySingleOrDefaultAsync<BookRow>(new CommandDefinition(sql.SelectBook, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var people = (await connection.QueryAsync<CreditRow>(new CommandDefinition(sql.SelectBookPeople, key, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var series = await connection.QueryAsync<SeriesEntryRow>(new CommandDefinition(sql.SelectBookSeries, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var files = await connection.QueryAsync<FileRow>(new CommandDefinition(sql.SelectFiles, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var chapters = await connection.QueryAsync<ChapterRow>(new CommandDefinition(sql.SelectChapters, key, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // What was stored passed these checks when it was saved, so a failure here is a damaged database.
        var details = AudiobookDetails.Create(
            row.BookId,
            row.LibraryId,
            [.. files.Select(file => new BookFile(file.PartId, file.DurationMs))],
            [.. chapters.Select(chapter => new BookChapter(chapter.Title, chapter.StartMs, chapter.EndMs))]);
        if (details.IsFailure)
        {
            throw new InvalidOperationException($"The stored timeline of the audiobook {bookId} is not valid: {details.Error}.");
        }

        var dated = details.Value.WithPublishedDate(row.PublishedDate);
        if (dated.IsFailure)
        {
            throw new InvalidOperationException($"The stored published date of the audiobook {bookId} is not valid: {dated.Error}.");
        }

        return dated.Value with
        {
            Subtitle = row.Subtitle,
            Publisher = row.Publisher,
            Language = row.Language,
            IsAbridged = row.IsAbridged,
            AuthorIds = [.. people.Where(credit => credit.Role == AuthorRole).Select(credit => credit.PersonId)],
            NarratorIds = [.. people.Where(credit => credit.Role == NarratorRole).Select(credit => credit.PersonId)],
            Series = [.. series.Select(entry => new BookSeriesEntry(entry.SeriesId, entry.Position))],
        };
    }

    /// <inheritdoc/>
    public async Task<int> DeleteUnusedAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { LibraryId = libraryId };
        var people = await connection.ExecuteAsync(new CommandDefinition(sql.DeleteUnusedPeople, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var series = await connection.ExecuteAsync(new CommandDefinition(sql.DeleteUnusedSeries, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return people + series;
    }

    private async Task<T> EnsureNamedAsync<T>(string insert, string selectByKey, T candidate, Guid libraryId, string identityKey, Func<NamedRow, T> map, CancellationToken cancellationToken)
        where T : notnull
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(insert, candidate, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // The insert did nothing when the key was taken, perhaps by another scan just now: read what is stored.
        var row = await connection.QuerySingleAsync<NamedRow>(new CommandDefinition(
            selectByKey, new { LibraryId = libraryId, IdentityKey = identityKey }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return map(row);
    }

    // One credit per person and role, in the order given.
    private static IEnumerable<object> Credits(Guid bookId, IReadOnlyList<Guid> personIds, string role) =>
        personIds.Distinct().Select((personId, position) => new { BookId = bookId, PersonId = personId, Role = role, Position = position });

    private static BookPerson ToPerson(NamedRow row) => new(row.Id, row.LibraryId, row.Name, row.SortName, row.IdentityKey, row.DateAdded);

    private static BookSeries ToSeries(NamedRow row) => new(row.Id, row.LibraryId, row.Name, row.SortName, row.IdentityKey, row.DateAdded);

    private static async Task ExecuteAsync(DbConnection connection, DbTransaction transaction, string statement, object parameters, CancellationToken cancellationToken)
    {
        // A list with no rows inserts nothing; Dapper would still run the statement once per element, so none.
        if (parameters is Array { Length: 0 })
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(statement, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private sealed class NamedRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Name { get; init; } = string.Empty;

        public string SortName { get; init; } = string.Empty;

        public string IdentityKey { get; init; } = string.Empty;

        public DateTimeOffset DateAdded { get; init; }
    }

    private sealed class BookRow
    {
        public Guid BookId { get; init; }

        public Guid LibraryId { get; init; }

        public string? Subtitle { get; init; }

        public string? Publisher { get; init; }

        public string? PublishedDate { get; init; }

        public string? Language { get; init; }

        public bool? IsAbridged { get; init; }
    }

    private sealed class CreditRow
    {
        public Guid PersonId { get; init; }

        public string Role { get; init; } = string.Empty;
    }

    private sealed class SeriesEntryRow
    {
        public Guid SeriesId { get; init; }

        public string? Position { get; init; }
    }

    private sealed class FileRow
    {
        public Guid? PartId { get; init; }

        public long DurationMs { get; init; }
    }

    private sealed class ChapterRow
    {
        public string Title { get; init; } = string.Empty;

        public long StartMs { get; init; }

        public long EndMs { get; init; }
    }
}
