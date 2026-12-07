-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-05, SQLite's version of migrations/postgres/0002_create_lyrics.sql (the reference; its comments explain the table).

CREATE TABLE plugin_music_lyrics (
    track_id        TEXT    NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    source          TEXT    NOT NULL,
    synced          TEXT    NULL,
    plain           TEXT    NULL,
    is_instrumental INTEGER NOT NULL,
    checked_at      TEXT    NOT NULL,
    CONSTRAINT plugin_music_lyrics_source_known CHECK (source IN ('sidecar', 'embedded', 'lrclib', 'none')),
    CONSTRAINT plugin_music_lyrics_synced_not_empty CHECK (synced <> ''),
    CONSTRAINT plugin_music_lyrics_plain_not_empty CHECK (plain <> ''),
    CONSTRAINT plugin_music_lyrics_synced_with_plain CHECK (synced IS NULL OR plain IS NOT NULL),
    CONSTRAINT plugin_music_lyrics_is_instrumental_is_boolean CHECK (is_instrumental IN (0, 1)),
    CONSTRAINT plugin_music_lyrics_none_is_empty CHECK ((source = 'none') = (plain IS NULL AND is_instrumental = 0))
) STRICT;
