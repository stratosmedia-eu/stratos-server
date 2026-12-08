// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Music;
using Stratos.Plugin.Music.Queries;

namespace Stratos.Plugin.Music.Data.Postgres;

/// <summary>The read statements of the music API in PostgreSQL, the reference dialect (D-15).</summary>
internal static class PostgresMusicQuerySql
{
    private const string AlbumColumns = """
        i.id, i.library_id, i.title, i.year, i.date_added, i.external_ids,
        a.album_artist, a.is_compilation, a.primary_type, a.release_date, a.original_year,
        (SELECT count(*) FROM media_items AS c WHERE c.parent_id = i.id) AS track_count,
        (SELECT sum(c.duration_ms) FROM media_items AS c WHERE c.parent_id = i.id) AS duration_ms
        """;

    private const string TrackColumns = """
        i.id, i.parent_id AS album_id, p.title AS album_title, i.title, i.index_number AS track_number, i.duration_ms,
        t.disc_number, t.artist_credit, t.work, t.movement_name, t.movement_number, t.movement_count,
        EXISTS (SELECT 1 FROM plugin_music_lyrics AS l WHERE l.track_id = i.id AND l.source <> 'none') AS has_lyrics
        """;

    /// <summary>Gets the statements.</summary>
    public static MusicQuerySql Instance { get; } = new()
    {
        IdList = ids => ids.ToArray(),
        SelectArtists = """
            SELECT ar.id, ar.library_id, ar.name, ar.sort_name, ar.musicbrainz_artist_id,
                   (SELECT count(*) FROM plugin_music_album_artists AS aa WHERE aa.artist_id = ar.id) AS album_count,
                   count(*) OVER () AS total
            FROM plugin_music_artists AS ar
            WHERE ar.library_id = ANY(@LibraryIds)
              AND (@Search IS NULL OR strpos(lower(ar.name), lower(@Search)) > 0)
              AND (NOT @AlbumArtistsOnly OR EXISTS (SELECT 1 FROM plugin_music_album_artists AS aa WHERE aa.artist_id = ar.id))
            ORDER BY ar.sort_name COLLATE "und-x-icu", ar.id
            LIMIT @Limit OFFSET @Offset
            """,
        SelectArtist = """
            SELECT ar.id, ar.library_id, ar.name, ar.sort_name, ar.musicbrainz_artist_id,
                   (SELECT count(*) FROM plugin_music_album_artists AS aa WHERE aa.artist_id = ar.id) AS album_count,
                   1 AS total
            FROM plugin_music_artists AS ar
            WHERE ar.id = @Id AND ar.library_id = ANY(@LibraryIds)
            """,
        SelectAlbums = $"""
            SELECT {AlbumColumns}, count(*) OVER () AS total
            FROM media_items AS i JOIN plugin_music_albums AS a ON a.media_item_id = i.id
            WHERE i.library_id = ANY(@LibraryIds) AND i.kind = 'album'
              AND (@Id IS NULL OR i.id = @Id)
              AND (@ArtistId IS NULL OR EXISTS (SELECT 1 FROM plugin_music_album_artists AS aa WHERE aa.album_id = i.id AND aa.artist_id = @ArtistId))
              AND (@AppearsOnArtistId IS NULL OR (
                    EXISTS (SELECT 1 FROM media_items AS c JOIN plugin_music_track_artists AS ta ON ta.track_id = c.id
                            WHERE c.parent_id = i.id AND ta.artist_id = @AppearsOnArtistId)
                    AND NOT EXISTS (SELECT 1 FROM plugin_music_album_artists AS aa WHERE aa.album_id = i.id AND aa.artist_id = @AppearsOnArtistId)))
              AND (@Genre IS NULL OR EXISTS (SELECT 1 FROM plugin_music_genres AS g WHERE g.media_item_id = i.id AND lower(g.name) = lower(@Genre)))
            """,
        AlbumOrder = new Dictionary<AlbumSort, string>
        {
            [AlbumSort.Title] = "ORDER BY i.sort_title COLLATE \"und-x-icu\" {0}, i.id {0}",
            [AlbumSort.DateAdded] = "ORDER BY i.date_added {0}, i.id {0}",
            [AlbumSort.Year] = "ORDER BY (i.year IS NULL), i.year {0}, i.sort_title COLLATE \"und-x-icu\", i.id",
        },
        Page = "LIMIT @Limit OFFSET @Offset",
        SelectAlbumArtists = """
            SELECT aa.album_id, ar.id, ar.name
            FROM plugin_music_album_artists AS aa JOIN plugin_music_artists AS ar ON ar.id = aa.artist_id
            WHERE aa.album_id = ANY(@Ids)
            ORDER BY aa.album_id, aa.position
            """,
        SelectGenres = "SELECT media_item_id AS item_id, name FROM plugin_music_genres WHERE media_item_id = ANY(@Ids) ORDER BY media_item_id, position",
        SelectDiscs = "SELECT disc_number AS number, subtitle FROM plugin_music_discs WHERE album_id = @Id ORDER BY disc_number",
        SelectAlbumTracks = $"""
            SELECT {TrackColumns}
            FROM media_items AS i JOIN plugin_music_tracks AS t ON t.media_item_id = i.id JOIN media_items AS p ON p.id = i.parent_id
            WHERE i.parent_id = @Id AND i.library_id = ANY(@LibraryIds)
            ORDER BY t.disc_number, (i.index_number IS NULL), i.index_number, i.sort_title COLLATE "und-x-icu", i.id
            """,
        SelectItemIdsByArtists = """
            SELECT i.id
            FROM media_items AS i
            WHERE i.library_id = ANY(@LibraryIds)
              AND ((i.kind = 'album' AND EXISTS (
                        SELECT 1 FROM plugin_music_album_artists AS aa
                        JOIN plugin_music_artists AS ar ON ar.id = aa.artist_id AND ar.library_id = i.library_id
                        WHERE aa.album_id = i.id AND aa.artist_id = ANY(@ArtistIds)))
                OR (i.kind = 'track' AND EXISTS (
                        SELECT 1 FROM plugin_music_track_artists AS ta
                        JOIN plugin_music_artists AS ar ON ar.id = ta.artist_id AND ar.library_id = i.library_id
                        WHERE ta.track_id = i.id AND ta.role IN ('artist', 'albumArtist') AND ta.artist_id = ANY(@ArtistIds))))
            """,
        SelectTracks = $"""
            SELECT {TrackColumns}
            FROM media_items AS i JOIN plugin_music_tracks AS t ON t.media_item_id = i.id JOIN media_items AS p ON p.id = i.parent_id
            WHERE i.id = ANY(@Ids) AND i.library_id = ANY(@LibraryIds)
            """,
        SelectTrackArtists = """
            SELECT ta.track_id, ar.id, ar.name, ta.role
            FROM plugin_music_track_artists AS ta JOIN plugin_music_artists AS ar ON ar.id = ta.artist_id
            WHERE ta.track_id = ANY(@Ids)
            ORDER BY ta.track_id, ta.role, ta.position
            """,
        SelectGenreCounts = """
            SELECT min(g.name) AS name, count(DISTINCT g.media_item_id) AS album_count
            FROM plugin_music_genres AS g JOIN media_items AS i ON i.id = g.media_item_id
            WHERE i.kind = 'album' AND i.library_id = ANY(@LibraryIds)
            GROUP BY lower(g.name)
            ORDER BY lower(g.name) COLLATE "und-x-icu"
            """,
        SelectRecentlyPlayed = """
            SELECT s.media_item_id
            FROM playback_states AS s JOIN media_items AS i ON i.id = s.media_item_id
            WHERE s.profile_id = @ProfileId AND s.last_played_at IS NOT NULL AND i.kind = 'track' AND i.library_id = ANY(@LibraryIds)
            ORDER BY s.last_played_at DESC, s.media_item_id
            LIMIT @Limit
            """,
        SelectPlaylists = """
            SELECT p.id, p.name, p.date_created, p.date_modified,
                   (SELECT count(*) FROM plugin_music_playlist_tracks AS pt JOIN media_items AS i ON i.id = pt.track_id
                    WHERE pt.playlist_id = p.id AND i.library_id = ANY(@LibraryIds)) AS track_count,
                   (SELECT coalesce(sum(i.duration_ms), 0) FROM plugin_music_playlist_tracks AS pt JOIN media_items AS i ON i.id = pt.track_id
                    WHERE pt.playlist_id = p.id AND i.library_id = ANY(@LibraryIds)) AS duration_ms
            FROM plugin_music_playlists AS p
            WHERE p.profile_id = @ProfileId AND (@Id IS NULL OR p.id = @Id)
            ORDER BY lower(p.name) COLLATE "und-x-icu", p.id
            """,
    };
}
