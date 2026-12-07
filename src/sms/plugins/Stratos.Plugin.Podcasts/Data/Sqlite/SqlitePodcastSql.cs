// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Data.Sqlite;

/// <summary>The statements of the podcast store in SQLite (D-15); the same text as PostgreSQL's, kept apart so either can change alone. Times are fixed-width UTC text, so they compare in time order.</summary>
internal static class SqlitePodcastSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    private const string ShowColumns = """
        media_item_id AS show_id, library_id, feed_url, author, description, language, link, image_url, is_explicit, etag,
        last_modified, last_refreshed_at, next_refresh_at, failure_count, last_error
        """;

    /// <summary>Gets the statements.</summary>
    public static PodcastSql Instance { get; } = new()
    {
        Provider = ProviderName,
        SelectShowIdByFeedUrl = "SELECT media_item_id FROM plugin_podcasts_shows WHERE library_id = @LibraryId AND feed_url = @FeedUrl",
        SelectShow = $"SELECT {ShowColumns} FROM plugin_podcasts_shows WHERE media_item_id = @Id",
        UpsertShow = """
            INSERT INTO plugin_podcasts_shows (media_item_id, library_id, feed_url, author, description, language, link, image_url,
                                               is_explicit, etag, last_modified, last_refreshed_at, next_refresh_at, failure_count, last_error)
            VALUES (@ShowId, @LibraryId, @FeedUrl, @Author, @Description, @Language, @Link, @ImageUrl,
                    @IsExplicit, @ETag, @LastModified, @LastRefreshedAt, @NextRefreshAt, @FailureCount, @LastError)
            ON CONFLICT (media_item_id) DO UPDATE SET
                feed_url = excluded.feed_url, author = excluded.author, description = excluded.description, language = excluded.language,
                link = excluded.link, image_url = excluded.image_url, is_explicit = excluded.is_explicit, etag = excluded.etag,
                last_modified = excluded.last_modified, last_refreshed_at = excluded.last_refreshed_at,
                next_refresh_at = excluded.next_refresh_at, failure_count = excluded.failure_count, last_error = excluded.last_error
            """,
        SelectDueShows = $"SELECT {ShowColumns} FROM plugin_podcasts_shows WHERE next_refresh_at <= @Now ORDER BY next_refresh_at, media_item_id LIMIT @Limit",
        SelectEpisodeIds = "SELECT guid AS feed_guid, media_item_id AS episode_id FROM plugin_podcasts_episodes WHERE show_id = @Id",
        SelectEpisode = """
            SELECT media_item_id AS episode_id, library_id, show_id, guid AS feed_guid, enclosure_url, enclosure_type, enclosure_length, published_at,
                   season_number, episode_number, episode_type, is_explicit, description, link, image_url
            FROM plugin_podcasts_episodes WHERE media_item_id = @Id
            """,
        UpsertEpisode = """
            INSERT INTO plugin_podcasts_episodes (media_item_id, library_id, show_id, guid, enclosure_url, enclosure_type, enclosure_length,
                                                  published_at, season_number, episode_number, episode_type, is_explicit, description, link, image_url)
            VALUES (@EpisodeId, @LibraryId, @ShowId, @FeedGuid, @EnclosureUrl, @EnclosureType, @EnclosureLength,
                    @PublishedAt, @SeasonNumber, @EpisodeNumber, @EpisodeType, @IsExplicit, @Description, @Link, @ImageUrl)
            ON CONFLICT (media_item_id) DO UPDATE SET
                enclosure_url = excluded.enclosure_url, enclosure_type = excluded.enclosure_type, enclosure_length = excluded.enclosure_length,
                published_at = excluded.published_at, season_number = excluded.season_number, episode_number = excluded.episode_number,
                episode_type = excluded.episode_type, is_explicit = excluded.is_explicit, description = excluded.description,
                link = excluded.link, image_url = excluded.image_url
            """,
    };
}
