-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-04, SQLite's version of migrations/postgres/0004_create_audio_analysis.sql (the reference; its comments explain
-- the tables). Types as in the provider's README: uuid and timestamptz are TEXT, bytea is BLOB.

CREATE TABLE plugin_music_track_analysis (
    track_id          TEXT    NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    analysis_key      TEXT    NOT NULL,
    duration_ms       INTEGER NOT NULL,
    integrated_lufs   REAL    NOT NULL,
    loudness_range_lu REAL    NOT NULL,
    true_peak_dbtp    REAL    NULL,
    waveform_peaks    BLOB    NOT NULL,
    analyzed_at       TEXT    NOT NULL,
    CONSTRAINT plugin_music_track_analysis_key_not_empty CHECK (analysis_key <> ''),
    CONSTRAINT plugin_music_track_analysis_duration_positive CHECK (duration_ms > 0),
    CONSTRAINT plugin_music_track_analysis_peaks_not_empty CHECK (length(waveform_peaks) > 0)
) STRICT;

CREATE TABLE plugin_music_album_loudness (
    album_id        TEXT    NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    integrated_lufs REAL    NOT NULL,
    true_peak_dbtp  REAL    NULL,
    track_count     INTEGER NOT NULL,
    analyzed_at     TEXT    NOT NULL,
    CONSTRAINT plugin_music_album_loudness_tracks_positive CHECK (track_count > 0)
) STRICT;
