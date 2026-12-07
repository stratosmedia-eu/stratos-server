-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-05: the lyrics of a track, one row per track, from the first source that had them: a '.lrc' file next to the
-- track ('sidecar'), the file's own tags ('embedded'), or LRCLIB ('lrclib').
--  * synced: LRC text with a time on every line ('[00:12.34]Line'), normalized; NULL when only plain text is known.
--  * plain: the words without times; set whenever synced is, so a client that cannot follow times shows them anyway.
--  * is_instrumental: LRCLIB's answer that the track has no words.
--  * A row with source 'none' remembers that LRCLIB had nothing, so it is not asked again before checked_at is old.

CREATE TABLE plugin_music_lyrics (
    track_id        uuid        PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    source          text        NOT NULL,
    synced          text        NULL,
    plain           text        NULL,
    is_instrumental boolean     NOT NULL,
    checked_at      timestamptz NOT NULL,
    CONSTRAINT plugin_music_lyrics_source_known CHECK (source IN ('sidecar', 'embedded', 'lrclib', 'none')),
    CONSTRAINT plugin_music_lyrics_synced_not_empty CHECK (synced <> ''),
    CONSTRAINT plugin_music_lyrics_plain_not_empty CHECK (plain <> ''),
    CONSTRAINT plugin_music_lyrics_synced_with_plain CHECK (synced IS NULL OR plain IS NOT NULL),
    CONSTRAINT plugin_music_lyrics_none_is_empty CHECK ((source = 'none') = (plain IS NULL AND NOT is_instrumental))
);
