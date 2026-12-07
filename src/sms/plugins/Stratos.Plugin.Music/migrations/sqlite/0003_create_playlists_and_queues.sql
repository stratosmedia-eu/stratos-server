-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-07, SQLite's version of migrations/postgres/0003_create_playlists_and_queues.sql (the reference; its comments
-- explain the tables).

CREATE TABLE plugin_music_playlists (
    id            TEXT NOT NULL PRIMARY KEY,
    profile_id    TEXT NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    name          TEXT NOT NULL COLLATE stratos_unicode,
    date_created  TEXT NOT NULL,
    date_modified TEXT NOT NULL,
    CONSTRAINT plugin_music_playlists_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_music_playlists_modified_not_before_created CHECK (date_modified >= date_created)
) STRICT;

CREATE INDEX plugin_music_playlists_profile_idx ON plugin_music_playlists (profile_id, name);

CREATE TABLE plugin_music_playlist_tracks (
    playlist_id TEXT    NOT NULL REFERENCES plugin_music_playlists (id) ON DELETE CASCADE,
    position    INTEGER NOT NULL,
    track_id    TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_playlist_tracks_pkey PRIMARY KEY (playlist_id, position),
    CONSTRAINT plugin_music_playlist_tracks_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_music_playlist_tracks_track_idx ON plugin_music_playlist_tracks (track_id);

CREATE TABLE plugin_music_play_queues (
    profile_id       TEXT    NOT NULL PRIMARY KEY REFERENCES profiles (id) ON DELETE CASCADE,
    current_position INTEGER NOT NULL,
    position_ms      INTEGER NOT NULL,
    updated_at       TEXT    NOT NULL,
    CONSTRAINT plugin_music_play_queues_current_position_not_negative CHECK (current_position >= 0),
    CONSTRAINT plugin_music_play_queues_position_ms_not_negative CHECK (position_ms >= 0)
) STRICT;

CREATE TABLE plugin_music_play_queue_tracks (
    profile_id TEXT    NOT NULL REFERENCES plugin_music_play_queues (profile_id) ON DELETE CASCADE,
    position   INTEGER NOT NULL,
    track_id   TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_play_queue_tracks_pkey PRIMARY KEY (profile_id, position),
    CONSTRAINT plugin_music_play_queue_tracks_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_music_play_queue_tracks_track_idx ON plugin_music_play_queue_tracks (track_id);
