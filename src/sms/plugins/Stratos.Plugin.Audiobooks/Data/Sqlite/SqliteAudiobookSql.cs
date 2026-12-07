// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Data.Sqlite;

/// <summary>The statements of the audiobook store in SQLite (D-15); written like the PostgreSQL ones. Sort names sort by the column's <c>stratos_unicode</c> collation.</summary>
internal static class SqliteAudiobookSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    private const string NamedColumns = "id, library_id, name, sort_name, identity_key, date_added";

    /// <summary>Gets the statements.</summary>
    public static AudiobookSql Instance { get; } = new()
    {
        Provider = ProviderName,
        InsertPersonIfNew = $"""
            INSERT INTO plugin_audiobooks_people ({NamedColumns})
            VALUES (@Id, @LibraryId, @Name, @SortName, @IdentityKey, @DateAdded)
            ON CONFLICT (library_id, identity_key) DO NOTHING
            """,
        SelectPersonByKey = $"SELECT {NamedColumns} FROM plugin_audiobooks_people WHERE library_id = @LibraryId AND identity_key = @IdentityKey",
        SelectPerson = $"SELECT {NamedColumns} FROM plugin_audiobooks_people WHERE id = @Id",
        SelectPeople = $"SELECT {NamedColumns} FROM plugin_audiobooks_people WHERE library_id = @LibraryId ORDER BY sort_name, id",
        InsertSeriesIfNew = $"""
            INSERT INTO plugin_audiobooks_series ({NamedColumns})
            VALUES (@Id, @LibraryId, @Name, @SortName, @IdentityKey, @DateAdded)
            ON CONFLICT (library_id, identity_key) DO NOTHING
            """,
        SelectSeriesByKey = $"SELECT {NamedColumns} FROM plugin_audiobooks_series WHERE library_id = @LibraryId AND identity_key = @IdentityKey",
        SelectSeries = $"SELECT {NamedColumns} FROM plugin_audiobooks_series WHERE id = @Id",
        UpsertBook = """
            INSERT INTO plugin_audiobooks_books (media_item_id, library_id, subtitle, publisher, published_date, language, is_abridged)
            VALUES (@BookId, @LibraryId, @Subtitle, @Publisher, @PublishedDate, @Language, @IsAbridged)
            ON CONFLICT (media_item_id) DO UPDATE SET
                library_id = excluded.library_id, subtitle = excluded.subtitle, publisher = excluded.publisher,
                published_date = excluded.published_date, language = excluded.language, is_abridged = excluded.is_abridged
            """,
        SelectBook = """
            SELECT media_item_id AS book_id, library_id, subtitle, publisher, published_date, language, is_abridged
            FROM plugin_audiobooks_books WHERE media_item_id = @Id
            """,
        DeleteBookPeople = "DELETE FROM plugin_audiobooks_book_people WHERE book_id = @Id",
        InsertBookPerson = "INSERT INTO plugin_audiobooks_book_people (book_id, person_id, role, position) VALUES (@BookId, @PersonId, @Role, @Position)",
        SelectBookPeople = "SELECT person_id, role FROM plugin_audiobooks_book_people WHERE book_id = @Id ORDER BY role, position",
        DeleteBookSeries = "DELETE FROM plugin_audiobooks_book_series WHERE book_id = @Id",
        InsertBookSeries = "INSERT INTO plugin_audiobooks_book_series (book_id, series_id, position) VALUES (@BookId, @SeriesId, @Position)",
        SelectBookSeries = """
            SELECT entry.series_id, entry.position
            FROM plugin_audiobooks_book_series entry
            JOIN plugin_audiobooks_series series ON series.id = entry.series_id
            WHERE entry.book_id = @Id ORDER BY series.sort_name, series.id
            """,
        DeleteFiles = "DELETE FROM plugin_audiobooks_files WHERE book_id = @Id",
        InsertFile = "INSERT INTO plugin_audiobooks_files (book_id, position, part_id, duration_ms) VALUES (@BookId, @Position, @PartId, @DurationMs)",
        SelectFiles = "SELECT part_id, duration_ms FROM plugin_audiobooks_files WHERE book_id = @Id ORDER BY position",
        DeleteChapters = "DELETE FROM plugin_audiobooks_chapters WHERE book_id = @Id",
        InsertChapter = "INSERT INTO plugin_audiobooks_chapters (book_id, position, title, start_ms, end_ms) VALUES (@BookId, @Position, @Title, @StartMs, @EndMs)",
        SelectChapters = "SELECT title, start_ms, end_ms FROM plugin_audiobooks_chapters WHERE book_id = @Id ORDER BY position",
        DeleteUnusedPeople = """
            DELETE FROM plugin_audiobooks_people
            WHERE library_id = @LibraryId
              AND NOT EXISTS (SELECT 1 FROM plugin_audiobooks_book_people credit WHERE credit.person_id = plugin_audiobooks_people.id)
            """,
        DeleteUnusedSeries = """
            DELETE FROM plugin_audiobooks_series
            WHERE library_id = @LibraryId
              AND NOT EXISTS (SELECT 1 FROM plugin_audiobooks_book_series entry WHERE entry.series_id = plugin_audiobooks_series.id)
            """,
    };
}
