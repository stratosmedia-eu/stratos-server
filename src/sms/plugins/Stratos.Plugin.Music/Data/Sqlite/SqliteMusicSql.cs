// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Data.Sqlite;

/// <summary>The statements of the music store in SQLite (D-15); written like the PostgreSQL ones, which are the reference.</summary>
internal static class SqliteMusicSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    private const string ArtistColumns = "id, library_id, name, sort_name, identity_key, musicbrainz_artist_id, date_added";

    /// <summary>Gets the statements.</summary>
    public static MusicSql Instance { get; } = new()
    {
        Provider = ProviderName,
        InsertArtistIfNew = $"""
            INSERT INTO plugin_music_artists ({ArtistColumns})
            VALUES (@Id, @LibraryId, @Name, @SortName, @IdentityKey, @MusicBrainzArtistId, @DateAdded)
            ON CONFLICT (library_id, identity_key) DO NOTHING
            """,
        SelectArtistByKey = $"SELECT {ArtistColumns} FROM plugin_music_artists WHERE library_id = @LibraryId AND identity_key = @IdentityKey",
        SelectArtist = $"SELECT {ArtistColumns} FROM plugin_music_artists WHERE id = @Id",
        SelectArtists = $"SELECT {ArtistColumns} FROM plugin_music_artists WHERE library_id = @LibraryId ORDER BY sort_name, id",
        SelectAlbumIdByKey = "SELECT media_item_id FROM plugin_music_albums WHERE library_id = @LibraryId AND grouping_key = @GroupingKey",
        SelectAlbum = """
            SELECT media_item_id AS album_id, library_id, grouping_key, album_artist, primary_type, is_compilation, release_date,
                   original_year, musicbrainz_release_id, musicbrainz_release_group_id
            FROM plugin_music_albums WHERE media_item_id = @Id
            """,
        SelectAlbumArtists = "SELECT artist_id FROM plugin_music_album_artists WHERE album_id = @Id ORDER BY position",
        SelectDiscs = "SELECT disc_number AS number, subtitle FROM plugin_music_discs WHERE album_id = @Id ORDER BY disc_number",
        SelectGenres = "SELECT name FROM plugin_music_genres WHERE media_item_id = @Id ORDER BY position",
        UpsertAlbum = """
            INSERT INTO plugin_music_albums (media_item_id, library_id, grouping_key, album_artist, primary_type, is_compilation,
                                             release_date, original_year, musicbrainz_release_id, musicbrainz_release_group_id)
            VALUES (@AlbumId, @LibraryId, @GroupingKey, @AlbumArtist, @PrimaryType, @IsCompilation,
                    @ReleaseDate, @OriginalYear, @MusicBrainzReleaseId, @MusicBrainzReleaseGroupId)
            ON CONFLICT (media_item_id) DO UPDATE SET
                library_id = excluded.library_id, grouping_key = excluded.grouping_key, album_artist = excluded.album_artist,
                primary_type = excluded.primary_type, is_compilation = excluded.is_compilation, release_date = excluded.release_date,
                original_year = excluded.original_year, musicbrainz_release_id = excluded.musicbrainz_release_id,
                musicbrainz_release_group_id = excluded.musicbrainz_release_group_id
            """,
        DeleteAlbumArtists = "DELETE FROM plugin_music_album_artists WHERE album_id = @Id",
        InsertAlbumArtist = "INSERT INTO plugin_music_album_artists (album_id, artist_id, position) VALUES (@OwnerId, @ArtistId, @Position)",
        DeleteDiscs = "DELETE FROM plugin_music_discs WHERE album_id = @Id",
        InsertDisc = "INSERT INTO plugin_music_discs (album_id, disc_number, subtitle) VALUES (@OwnerId, @Number, @Subtitle)",
        DeleteGenres = "DELETE FROM plugin_music_genres WHERE media_item_id = @Id",
        InsertGenre = "INSERT INTO plugin_music_genres (media_item_id, position, name) VALUES (@OwnerId, @Position, @Name)",
        SelectTrack = """
            SELECT media_item_id AS track_id, disc_number, artist_credit, work, movement_name, movement_number, movement_count, isrc,
                   musicbrainz_recording_id, musicbrainz_track_id
            FROM plugin_music_tracks WHERE media_item_id = @Id
            """,
        SelectTrackArtists = "SELECT artist_id, role FROM plugin_music_track_artists WHERE track_id = @Id ORDER BY role, position",
        UpsertTrack = """
            INSERT INTO plugin_music_tracks (media_item_id, disc_number, artist_credit, work, movement_name, movement_number,
                                             movement_count, isrc, musicbrainz_recording_id, musicbrainz_track_id)
            VALUES (@TrackId, @DiscNumber, @ArtistCredit, @Work, @MovementName, @MovementNumber,
                    @MovementCount, @Isrc, @MusicBrainzRecordingId, @MusicBrainzTrackId)
            ON CONFLICT (media_item_id) DO UPDATE SET
                disc_number = excluded.disc_number, artist_credit = excluded.artist_credit, work = excluded.work,
                movement_name = excluded.movement_name, movement_number = excluded.movement_number,
                movement_count = excluded.movement_count, isrc = excluded.isrc,
                musicbrainz_recording_id = excluded.musicbrainz_recording_id, musicbrainz_track_id = excluded.musicbrainz_track_id
            """,
        DeleteTrackArtists = "DELETE FROM plugin_music_track_artists WHERE track_id = @Id",
        InsertTrackArtist = "INSERT INTO plugin_music_track_artists (track_id, artist_id, role, position) VALUES (@OwnerId, @ArtistId, @Role, @Position)",
        DeleteUnusedArtists = """
            DELETE FROM plugin_music_artists
            WHERE library_id = @LibraryId
              AND NOT EXISTS (SELECT 1 FROM plugin_music_album_artists AS aa WHERE aa.artist_id = plugin_music_artists.id)
              AND NOT EXISTS (SELECT 1 FROM plugin_music_track_artists AS ta WHERE ta.artist_id = plugin_music_artists.id)
            """,
        SelectLyrics = "SELECT track_id, source, synced, plain, is_instrumental, checked_at FROM plugin_music_lyrics WHERE track_id = @Id",
        UpsertLyrics = """
            INSERT INTO plugin_music_lyrics (track_id, source, synced, plain, is_instrumental, checked_at)
            VALUES (@TrackId, @Source, @Synced, @Plain, @IsInstrumental, @CheckedAt)
            ON CONFLICT (track_id) DO UPDATE SET
                source = excluded.source, synced = excluded.synced, plain = excluded.plain,
                is_instrumental = excluded.is_instrumental, checked_at = excluded.checked_at
            """,
        SelectPlaylist = "SELECT id, profile_id, name, date_created, date_modified FROM plugin_music_playlists WHERE id = @Id",
        SelectPlaylistTracks = "SELECT track_id FROM plugin_music_playlist_tracks WHERE playlist_id = @Id ORDER BY position",
        UpsertPlaylist = """
            INSERT INTO plugin_music_playlists (id, profile_id, name, date_created, date_modified)
            VALUES (@Id, @ProfileId, @Name, @DateCreated, @DateModified)
            ON CONFLICT (id) DO UPDATE SET name = excluded.name, date_modified = excluded.date_modified
            """,
        DeletePlaylistTracks = "DELETE FROM plugin_music_playlist_tracks WHERE playlist_id = @Id",
        InsertPlaylistTrack = "INSERT INTO plugin_music_playlist_tracks (playlist_id, position, track_id) VALUES (@OwnerId, @Position, @TrackId)",
        DeletePlaylist = "DELETE FROM plugin_music_playlists WHERE id = @Id AND profile_id = @ProfileId",
        SelectPlayQueue = "SELECT profile_id, current_position, position_ms, updated_at FROM plugin_music_play_queues WHERE profile_id = @ProfileId",
        SelectPlayQueueTracks = "SELECT track_id FROM plugin_music_play_queue_tracks WHERE profile_id = @ProfileId ORDER BY position",
        UpsertPlayQueue = """
            INSERT INTO plugin_music_play_queues (profile_id, current_position, position_ms, updated_at)
            VALUES (@ProfileId, @CurrentPosition, @PositionMs, @UpdatedAt)
            ON CONFLICT (profile_id) DO UPDATE SET
                current_position = excluded.current_position, position_ms = excluded.position_ms, updated_at = excluded.updated_at
            """,
        DeletePlayQueueTracks = "DELETE FROM plugin_music_play_queue_tracks WHERE profile_id = @ProfileId",
        InsertPlayQueueTrack = "INSERT INTO plugin_music_play_queue_tracks (profile_id, position, track_id) VALUES (@OwnerId, @Position, @TrackId)",
    };
}
