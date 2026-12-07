// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Data.Sqlite;

/// <summary>The statements of the ebook store in SQLite (D-15); written like the PostgreSQL ones. Sort names sort by the column's <c>stratos_unicode</c> collation.</summary>
internal static class SqliteEbookSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    private const string NamedColumns = "id, library_id, name, sort_name, identity_key, date_added";

    /// <summary>Gets the statements.</summary>
    public static EbookSql Instance { get; } = new()
    {
        Provider = ProviderName,
        InsertAuthorIfNew = $"""
            INSERT INTO plugin_ebooks_authors ({NamedColumns})
            VALUES (@Id, @LibraryId, @Name, @SortName, @IdentityKey, @DateAdded)
            ON CONFLICT (library_id, identity_key) DO NOTHING
            """,
        SelectAuthorByKey = $"SELECT {NamedColumns} FROM plugin_ebooks_authors WHERE library_id = @LibraryId AND identity_key = @IdentityKey",
        SelectAuthor = $"SELECT {NamedColumns} FROM plugin_ebooks_authors WHERE id = @Id",
        SelectAuthors = $"SELECT {NamedColumns} FROM plugin_ebooks_authors WHERE library_id = @LibraryId ORDER BY sort_name, id",
        InsertSeriesIfNew = $"""
            INSERT INTO plugin_ebooks_series ({NamedColumns})
            VALUES (@Id, @LibraryId, @Name, @SortName, @IdentityKey, @DateAdded)
            ON CONFLICT (library_id, identity_key) DO NOTHING
            """,
        SelectSeriesByKey = $"SELECT {NamedColumns} FROM plugin_ebooks_series WHERE library_id = @LibraryId AND identity_key = @IdentityKey",
        SelectSeries = $"SELECT {NamedColumns} FROM plugin_ebooks_series WHERE id = @Id",
        UpsertBook = """
            INSERT INTO plugin_ebooks_books (media_item_id, library_id, format, subtitle, publisher, published_date, language, isbn, description, page_count)
            VALUES (@BookId, @LibraryId, @Format, @Subtitle, @Publisher, @PublishedDate, @Language, @Isbn, @Description, @PageCount)
            ON CONFLICT (media_item_id) DO UPDATE SET
                library_id = excluded.library_id, format = excluded.format, subtitle = excluded.subtitle, publisher = excluded.publisher,
                published_date = excluded.published_date, language = excluded.language, isbn = excluded.isbn,
                description = excluded.description, page_count = excluded.page_count
            """,
        SelectBook = """
            SELECT media_item_id AS book_id, library_id, format, subtitle, publisher, published_date, language, isbn, description, page_count
            FROM plugin_ebooks_books WHERE media_item_id = @Id
            """,
        DeleteBookAuthors = "DELETE FROM plugin_ebooks_book_authors WHERE book_id = @Id",
        InsertBookAuthor = "INSERT INTO plugin_ebooks_book_authors (book_id, author_id, position) VALUES (@BookId, @AuthorId, @Position)",
        SelectBookAuthors = "SELECT author_id FROM plugin_ebooks_book_authors WHERE book_id = @Id ORDER BY position",
        DeleteBookSeries = "DELETE FROM plugin_ebooks_book_series WHERE book_id = @Id",
        InsertBookSeries = "INSERT INTO plugin_ebooks_book_series (book_id, series_id, position) VALUES (@BookId, @SeriesId, @Position)",
        SelectBookSeries = """
            SELECT entry.series_id, entry.position
            FROM plugin_ebooks_book_series entry
            JOIN plugin_ebooks_series series ON series.id = entry.series_id
            WHERE entry.book_id = @Id ORDER BY series.sort_name, series.id
            """,
        DeleteUnusedAuthors = """
            DELETE FROM plugin_ebooks_authors
            WHERE library_id = @LibraryId
              AND NOT EXISTS (SELECT 1 FROM plugin_ebooks_book_authors credit WHERE credit.author_id = plugin_ebooks_authors.id)
            """,
        DeleteUnusedSeries = """
            DELETE FROM plugin_ebooks_series
            WHERE library_id = @LibraryId
              AND NOT EXISTS (SELECT 1 FROM plugin_ebooks_book_series entry WHERE entry.series_id = plugin_ebooks_series.id)
            """,
        UpsertReadingProgress = """
            INSERT INTO plugin_ebooks_reading_states (profile_id, book_id, cfi, percentage, updated_at)
            VALUES (@ProfileId, @BookId, @Cfi, @Percentage, @UpdatedAt)
            ON CONFLICT (profile_id, book_id) DO UPDATE SET
                cfi = excluded.cfi, percentage = excluded.percentage, updated_at = excluded.updated_at
            """,
        SelectReadingProgress = """
            SELECT profile_id, book_id, cfi, percentage, updated_at
            FROM plugin_ebooks_reading_states WHERE profile_id = @ProfileId AND book_id = @BookId
            """,
        ListContinueReading = """
            SELECT profile_id, book_id, cfi, percentage, updated_at
            FROM plugin_ebooks_reading_states
            WHERE profile_id = @ProfileId AND (percentage IS NULL OR percentage < 100)
            ORDER BY updated_at DESC, book_id
            LIMIT @Limit
            """,
    };
}
