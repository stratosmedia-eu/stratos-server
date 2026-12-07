// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Data.Sqlite;

/// <summary>The statements of the comic store in SQLite (D-15); the same text as PostgreSQL's, kept apart so either can change alone.</summary>
internal static class SqliteComicSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    /// <summary>Gets the statements.</summary>
    public static ComicSql Instance { get; } = new()
    {
        Provider = ProviderName,
        UpsertIssue = """
            INSERT INTO plugin_comics_issues (media_item_id, library_id, format, series_name, series_group, story_arc, number, volume, summary, publisher,
                                              published_date, language, is_manga, reading_direction, age_rating)
            VALUES (@IssueId, @LibraryId, @Format, @SeriesName, @SeriesGroup, @StoryArc, @Number, @Volume, @Summary, @Publisher,
                    @PublishedDate, @Language, @IsManga, @Direction, @AgeRating)
            ON CONFLICT (media_item_id) DO UPDATE SET
                library_id = excluded.library_id, format = excluded.format, series_name = excluded.series_name,
                series_group = excluded.series_group, story_arc = excluded.story_arc, number = excluded.number,
                volume = excluded.volume, summary = excluded.summary, publisher = excluded.publisher,
                published_date = excluded.published_date, language = excluded.language, is_manga = excluded.is_manga,
                reading_direction = excluded.reading_direction, age_rating = excluded.age_rating
            """,
        SelectIssue = """
            SELECT media_item_id AS issue_id, library_id, format, series_name, series_group, story_arc, number, volume, summary, publisher, published_date,
                   language, is_manga, reading_direction AS direction, age_rating
            FROM plugin_comics_issues WHERE media_item_id = @Id
            """,
        ListCollectionFields = """
            SELECT media_item_id AS issue_id, series_group, story_arc FROM plugin_comics_issues WHERE library_id = @LibraryId
            """,
        DeleteCredits = "DELETE FROM plugin_comics_credits WHERE issue_id = @Id",
        InsertCredit = "INSERT INTO plugin_comics_credits (issue_id, position, role, name) VALUES (@IssueId, @Position, @Role, @Name)",
        SelectCredits = "SELECT role, name FROM plugin_comics_credits WHERE issue_id = @Id ORDER BY position",
        DeletePages = "DELETE FROM plugin_comics_pages WHERE issue_id = @Id",
        InsertPage = """
            INSERT INTO plugin_comics_pages (issue_id, position, entry_name, size_bytes, page_type, is_double_page, width, height)
            VALUES (@IssueId, @Position, @EntryName, @SizeBytes, @Type, @IsDoublePage, @Width, @Height)
            """,
        SelectPages = """
            SELECT entry_name, size_bytes, page_type AS type, is_double_page, width, height
            FROM plugin_comics_pages WHERE issue_id = @Id ORDER BY position
            """,
        UpsertReadingProgress = """
            INSERT INTO plugin_comics_reading_states (profile_id, issue_id, page, page_count, updated_at)
            VALUES (@ProfileId, @IssueId, @Page, @PageCount, @UpdatedAt)
            ON CONFLICT (profile_id, issue_id) DO UPDATE SET
                page = excluded.page, page_count = excluded.page_count, updated_at = excluded.updated_at
            """,
        SelectReadingProgress = """
            SELECT profile_id, issue_id, page, page_count, updated_at
            FROM plugin_comics_reading_states WHERE profile_id = @ProfileId AND issue_id = @IssueId
            """,
        ListContinueReading = """
            SELECT profile_id, issue_id, page, page_count, updated_at
            FROM plugin_comics_reading_states
            WHERE profile_id = @ProfileId AND page < page_count
            ORDER BY updated_at DESC, issue_id
            LIMIT @Limit
            """,
    };
}
