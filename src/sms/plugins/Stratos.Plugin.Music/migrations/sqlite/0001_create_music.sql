-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-01: the music data model, SQLite's version of migrations/postgres/0001_create_music.sql (the reference; its
-- comments explain the model). Types as in the provider's README: uuid and timestamptz are TEXT, boolean is INTEGER.

CREATE TABLE plugin_music_artists (
    id                    TEXT NOT NULL PRIMARY KEY,
    library_id            TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name                  TEXT NOT NULL,
    sort_name             TEXT NOT NULL COLLATE stratos_unicode,
    identity_key          TEXT NOT NULL,
    musicbrainz_artist_id TEXT NULL,
    date_added            TEXT NOT NULL,
    CONSTRAINT plugin_music_artists_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_music_artists_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_music_artists_identity_key_known CHECK (identity_key GLOB 'mb:*' OR identity_key GLOB 'name:*')
) STRICT;

CREATE UNIQUE INDEX plugin_music_artists_library_identity_key ON plugin_music_artists (library_id, identity_key);
CREATE INDEX plugin_music_artists_library_sort_name_idx ON plugin_music_artists (library_id, sort_name, id);

CREATE TABLE plugin_music_albums (
    media_item_id                TEXT    NOT NULL PRIMARY KEY,
    library_id                   TEXT    NOT NULL,
    grouping_key                 TEXT    NOT NULL,
    album_artist                 TEXT    NOT NULL,
    primary_type                 TEXT    NULL,
    is_compilation               INTEGER NOT NULL,
    release_date                 TEXT    NULL,
    original_year                INTEGER NULL,
    musicbrainz_release_id       TEXT    NULL,
    musicbrainz_release_group_id TEXT    NULL,
    CONSTRAINT plugin_music_albums_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_albums_grouping_key_not_empty CHECK (grouping_key <> ''),
    CONSTRAINT plugin_music_albums_album_artist_not_empty CHECK (album_artist <> ''),
    CONSTRAINT plugin_music_albums_primary_type_known
        CHECK (primary_type IN ('album', 'single', 'ep', 'broadcast', 'other')),
    CONSTRAINT plugin_music_albums_is_compilation_is_boolean CHECK (is_compilation IN (0, 1)),
    CONSTRAINT plugin_music_albums_release_date_format
        CHECK (release_date GLOB '[0-9][0-9][0-9][0-9]'
            OR release_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
            OR release_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'),
    CONSTRAINT plugin_music_albums_original_year_in_range CHECK (original_year BETWEEN 1 AND 9999)
) STRICT;

CREATE UNIQUE INDEX plugin_music_albums_library_grouping_key ON plugin_music_albums (library_id, grouping_key);
CREATE INDEX plugin_music_albums_release_group_idx ON plugin_music_albums (musicbrainz_release_group_id)
    WHERE musicbrainz_release_group_id IS NOT NULL;

CREATE TABLE plugin_music_album_artists (
    album_id  TEXT    NOT NULL REFERENCES plugin_music_albums (media_item_id) ON DELETE CASCADE,
    artist_id TEXT    NOT NULL REFERENCES plugin_music_artists (id) ON DELETE CASCADE,
    position  INTEGER NOT NULL,
    CONSTRAINT plugin_music_album_artists_pkey PRIMARY KEY (album_id, artist_id),
    CONSTRAINT plugin_music_album_artists_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_music_album_artists_artist_idx ON plugin_music_album_artists (artist_id);

CREATE TABLE plugin_music_discs (
    album_id    TEXT    NOT NULL REFERENCES plugin_music_albums (media_item_id) ON DELETE CASCADE,
    disc_number INTEGER NOT NULL,
    subtitle    TEXT    NOT NULL,
    CONSTRAINT plugin_music_discs_pkey PRIMARY KEY (album_id, disc_number),
    CONSTRAINT plugin_music_discs_disc_number_positive CHECK (disc_number >= 1),
    CONSTRAINT plugin_music_discs_subtitle_not_empty CHECK (subtitle <> '')
) STRICT;

CREATE TABLE plugin_music_tracks (
    media_item_id            TEXT    NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    disc_number              INTEGER NOT NULL,
    artist_credit            TEXT    NULL,
    work                     TEXT    NULL,
    movement_name            TEXT    NULL,
    movement_number          INTEGER NULL,
    movement_count           INTEGER NULL,
    isrc                     TEXT    NULL,
    musicbrainz_recording_id TEXT    NULL,
    musicbrainz_track_id     TEXT    NULL,
    CONSTRAINT plugin_music_tracks_disc_number_positive CHECK (disc_number >= 1),
    CONSTRAINT plugin_music_tracks_artist_credit_not_empty CHECK (artist_credit <> ''),
    CONSTRAINT plugin_music_tracks_work_not_empty CHECK (work <> ''),
    CONSTRAINT plugin_music_tracks_movement_name_not_empty CHECK (movement_name <> ''),
    CONSTRAINT plugin_music_tracks_movement_number_positive CHECK (movement_number >= 1),
    CONSTRAINT plugin_music_tracks_movement_count_positive CHECK (movement_count >= 1),
    CONSTRAINT plugin_music_tracks_isrc_format
        CHECK (isrc GLOB '[A-Z][A-Z][A-Z0-9][A-Z0-9][A-Z0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')
) STRICT;

CREATE TABLE plugin_music_track_artists (
    track_id  TEXT    NOT NULL REFERENCES plugin_music_tracks (media_item_id) ON DELETE CASCADE,
    artist_id TEXT    NOT NULL REFERENCES plugin_music_artists (id) ON DELETE CASCADE,
    role      TEXT    NOT NULL,
    position  INTEGER NOT NULL,
    CONSTRAINT plugin_music_track_artists_pkey PRIMARY KEY (track_id, role, artist_id),
    CONSTRAINT plugin_music_track_artists_role_known
        CHECK (role IN ('artist', 'composer', 'conductor', 'performer', 'lyricist', 'arranger', 'remixer')),
    CONSTRAINT plugin_music_track_artists_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_music_track_artists_artist_idx ON plugin_music_track_artists (artist_id, role);

CREATE TABLE plugin_music_genres (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    position      INTEGER NOT NULL,
    name          TEXT    NOT NULL,
    CONSTRAINT plugin_music_genres_pkey PRIMARY KEY (media_item_id, position),
    CONSTRAINT plugin_music_genres_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_music_genres_name_not_empty CHECK (name <> '')
) STRICT;

CREATE INDEX plugin_music_genres_name_idx ON plugin_music_genres (name);
