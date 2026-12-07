// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Data;

/// <summary>The ebook store on either database: the Dapper calls are shared, the statements come from <see cref="EbookSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class EbookStore(IDbConnectionFactory db, EbookSql sql) : IEbookStore
{
    /// <inheritdoc/>
    public Task<NamedEntry> EnsureAuthorAsync(NamedEntry candidate, CancellationToken cancellationToken = default) =>
        EnsureAsync(sql.InsertAuthorIfNew, sql.SelectAuthorByKey, candidate, cancellationToken);

    /// <inheritdoc/>
    public Task<NamedEntry?> GetAuthorAsync(Guid authorId, CancellationToken cancellationToken = default) => GetNamedAsync(sql.SelectAuthor, authorId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NamedEntry>> ListAuthorsAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<NamedRow>(new CommandDefinition(sql.SelectAuthors, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToEntry())];
    }

    /// <inheritdoc/>
    public Task<NamedEntry> EnsureSeriesAsync(NamedEntry candidate, CancellationToken cancellationToken = default) =>
        EnsureAsync(sql.InsertSeriesIfNew, sql.SelectSeriesByKey, candidate, cancellationToken);

    /// <inheritdoc/>
    public Task<NamedEntry?> GetSeriesAsync(Guid seriesId, CancellationToken cancellationToken = default) => GetNamedAsync(sql.SelectSeries, seriesId, cancellationToken);

    /// <inheritdoc/>
    public async Task SaveBookAsync(EbookDetails book, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(book);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.UpsertBook, new
        {
            book.BookId,
            book.LibraryId,
            Format = book.Format.ToString().ToLowerInvariant(),
            Subtitle = BookText.Clean(book.Subtitle),
            Publisher = BookText.Clean(book.Publisher),
            book.PublishedDate,
            book.Language,
            book.Isbn,
            book.Description,
            book.PageCount,
        }, cancellationToken).ConfigureAwait(false);
        var key = new { Id = book.BookId };
        await ExecuteAsync(connection, transaction, sql.DeleteBookAuthors, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertBookAuthor,
            book.AuthorIds.Distinct().Select((authorId, position) => new { book.BookId, AuthorId = authorId, Position = position }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeleteBookSeries, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertBookSeries,
            book.Series.DistinctBy(entry => entry.SeriesId).Select(entry => new { book.BookId, entry.SeriesId, Position = BookText.Clean(entry.Position) }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<EbookDetails?> GetBookAsync(Guid bookId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { Id = bookId };
        var row = await connection.QuerySingleOrDefaultAsync<BookRow>(new CommandDefinition(sql.SelectBook, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var authors = await connection.QueryAsync<Guid>(new CommandDefinition(sql.SelectBookAuthors, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var series = await connection.QueryAsync<SeriesEntryRow>(new CommandDefinition(sql.SelectBookSeries, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new EbookDetails(row.BookId, row.LibraryId, Enum.Parse<BookFormat>(row.Format, ignoreCase: true))
        {
            Subtitle = row.Subtitle,
            Publisher = row.Publisher,
            PublishedDate = row.PublishedDate,
            Language = row.Language,
            Isbn = row.Isbn,
            Description = row.Description,
            PageCount = row.PageCount,
            AuthorIds = [.. authors],
            Series = [.. series.Select(entry => new BookSeriesEntry(entry.SeriesId, entry.Position))],
        };
    }

    /// <inheritdoc/>
    public async Task<int> DeleteUnusedAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { LibraryId = libraryId };
        var authors = await connection.ExecuteAsync(new CommandDefinition(sql.DeleteUnusedAuthors, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var series = await connection.ExecuteAsync(new CommandDefinition(sql.DeleteUnusedSeries, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return authors + series;
    }

    /// <inheritdoc/>
    public async Task SaveReadingProgressAsync(EbookReadingProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertReadingProgress, new
        {
            progress.ProfileId,
            progress.BookId,
            progress.Cfi,
            progress.Percentage,
            UpdatedAt = progress.UpdatedAt.ToUniversalTime(),
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<EbookReadingProgress?> GetReadingProgressAsync(Guid profileId, Guid bookId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ProgressRow>(new CommandDefinition(
            sql.SelectReadingProgress, new { ProfileId = profileId, BookId = bookId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToProgress();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EbookReadingProgress>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ProgressRow>(new CommandDefinition(
            sql.ListContinueReading, new { ProfileId = profileId, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToProgress())];
    }

    private async Task<NamedEntry> EnsureAsync(string insert, string selectByKey, NamedEntry candidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(insert, candidate, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // The insert did nothing when the key was taken, perhaps by another scan just now: read what is stored.
        var row = await connection.QuerySingleAsync<NamedRow>(new CommandDefinition(
            selectByKey, new { candidate.LibraryId, candidate.IdentityKey }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToEntry();
    }

    private async Task<NamedEntry?> GetNamedAsync(string select, Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<NamedRow>(new CommandDefinition(select, new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntry();
    }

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

        public NamedEntry ToEntry() => new(Id, LibraryId, Name, SortName, IdentityKey, DateAdded);
    }

    private sealed class BookRow
    {
        public Guid BookId { get; init; }

        public Guid LibraryId { get; init; }

        public string Format { get; init; } = "epub";

        public string? Subtitle { get; init; }

        public string? Publisher { get; init; }

        public string? PublishedDate { get; init; }

        public string? Language { get; init; }

        public string? Isbn { get; init; }

        public string? Description { get; init; }

        public int? PageCount { get; init; }
    }

    private sealed class SeriesEntryRow
    {
        public Guid SeriesId { get; init; }

        public string? Position { get; init; }
    }

    private sealed class ProgressRow
    {
        public Guid ProfileId { get; init; }

        public Guid BookId { get; init; }

        public string? Cfi { get; init; }

        public decimal? Percentage { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public EbookReadingProgress ToProgress() => new(ProfileId, BookId, Cfi, Percentage, UpdatedAt);
    }
}
