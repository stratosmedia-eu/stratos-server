-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-04: what the audio analysis jobs measured, one row per track and one per album.
--  * analysis_key: identifies the file the numbers are from (path and modification time); a different key means the
--    file changed and the track is analysed again.
--  * integrated_lufs / loudness_range_lu / true_peak_dbtp: EBU R128 (FFmpeg 'ebur128'). true_peak_dbtp is NULL when the
--    filter did not report it.
--  * waveform_peaks: one byte per bucket, 0 (silence) to 255 (full scale), the loudest sample of the bucket.
--  * Album loudness is the energy-weighted mean of its tracks' integrated loudness, written when every track of the
--    album has been analysed; track_count says how many tracks that was.

CREATE TABLE plugin_music_track_analysis (
    track_id          uuid             PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    analysis_key      text             NOT NULL,
    duration_ms       bigint           NOT NULL,
    integrated_lufs   double precision NOT NULL,
    loudness_range_lu double precision NOT NULL,
    true_peak_dbtp    double precision NULL,
    waveform_peaks    bytea            NOT NULL,
    analyzed_at       timestamptz      NOT NULL,
    CONSTRAINT plugin_music_track_analysis_key_not_empty CHECK (analysis_key <> ''),
    CONSTRAINT plugin_music_track_analysis_duration_positive CHECK (duration_ms > 0),
    CONSTRAINT plugin_music_track_analysis_peaks_not_empty CHECK (length(waveform_peaks) > 0)
);

CREATE TABLE plugin_music_album_loudness (
    album_id        uuid             PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    integrated_lufs double precision NOT NULL,
    true_peak_dbtp  double precision NULL,
    track_count     integer          NOT NULL,
    analyzed_at     timestamptz      NOT NULL,
    CONSTRAINT plugin_music_album_loudness_tracks_positive CHECK (track_count > 0)
);
