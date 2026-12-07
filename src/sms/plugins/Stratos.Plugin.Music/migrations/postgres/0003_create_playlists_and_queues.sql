-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-07: a profile's playlists and its play queue (GLOSSARY: playlist, play queue).
--  * A playlist belongs to one profile and holds tracks in order; a track that is deleted leaves its playlists, and the
--    positions keep their gaps (the order stays, the numbers are not reused until the list is saved again).
--  * A profile has one play queue: the tracks, the one playing (current_position), and how far into it, so another
--    device of the same profile resumes where the first stopped. updated_at tells which device wrote last.
--  * Tracks of a library the profile may no longer see stay stored; every read filters them out (D-13).

CREATE TABLE plugin_music_playlists (
    id            uuid        PRIMARY KEY,
    profile_id    uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    name          text        NOT NULL,
    date_created  timestamptz NOT NULL,
    date_modified timestamptz NOT NULL,
    CONSTRAINT plugin_music_playlists_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_music_playlists_modified_not_before_created CHECK (date_modified >= date_created)
);

CREATE INDEX plugin_music_playlists_profile_idx ON plugin_music_playlists (profile_id, name);

CREATE TABLE plugin_music_playlist_tracks (
    playlist_id uuid    NOT NULL REFERENCES plugin_music_playlists (id) ON DELETE CASCADE,
    position    integer NOT NULL,
    track_id    uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_playlist_tracks_pkey PRIMARY KEY (playlist_id, position),
    CONSTRAINT plugin_music_playlist_tracks_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_music_playlist_tracks_track_idx ON plugin_music_playlist_tracks (track_id);

CREATE TABLE plugin_music_play_queues (
    profile_id       uuid        PRIMARY KEY REFERENCES profiles (id) ON DELETE CASCADE,
    current_position integer     NOT NULL,
    position_ms      bigint      NOT NULL,
    updated_at       timestamptz NOT NULL,
    CONSTRAINT plugin_music_play_queues_current_position_not_negative CHECK (current_position >= 0),
    CONSTRAINT plugin_music_play_queues_position_ms_not_negative CHECK (position_ms >= 0)
);

CREATE TABLE plugin_music_play_queue_tracks (
    profile_id uuid    NOT NULL REFERENCES plugin_music_play_queues (profile_id) ON DELETE CASCADE,
    position   integer NOT NULL,
    track_id   uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_play_queue_tracks_pkey PRIMARY KEY (profile_id, position),
    CONSTRAINT plugin_music_play_queue_tracks_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_music_play_queue_tracks_track_idx ON plugin_music_play_queue_tracks (track_id);
