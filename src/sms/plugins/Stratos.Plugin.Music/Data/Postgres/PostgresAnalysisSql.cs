// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Data.Postgres;

/// <summary>The analysis statements for PostgreSQL, the reference dialect.</summary>
internal static class PostgresAnalysisSql
{
    private const string Columns = "track_id, analysis_key, duration_ms, integrated_lufs, loudness_range_lu, true_peak_dbtp, waveform_peaks, analyzed_at";

    /// <summary>Gets the statements.</summary>
    public static AnalysisSql Instance { get; } = new()
    {
        SelectTrack = $"SELECT {Columns} FROM plugin_music_track_analysis WHERE track_id = @Id",
        SelectTracks = $"SELECT {Columns} FROM plugin_music_track_analysis WHERE track_id = ANY(@Ids)",
        UpsertTrack = """
            INSERT INTO plugin_music_track_analysis (track_id, analysis_key, duration_ms, integrated_lufs, loudness_range_lu, true_peak_dbtp, waveform_peaks, analyzed_at)
            VALUES (@TrackId, @AnalysisKey, @DurationMs, @IntegratedLufs, @LoudnessRangeLu, @TruePeakDbtp, @WaveformPeaks, @AnalyzedAt)
            ON CONFLICT (track_id) DO UPDATE SET
                analysis_key = excluded.analysis_key, duration_ms = excluded.duration_ms, integrated_lufs = excluded.integrated_lufs,
                loudness_range_lu = excluded.loudness_range_lu, true_peak_dbtp = excluded.true_peak_dbtp,
                waveform_peaks = excluded.waveform_peaks, analyzed_at = excluded.analyzed_at
            """,
        SelectAlbum = "SELECT album_id, integrated_lufs, true_peak_dbtp, track_count, analyzed_at FROM plugin_music_album_loudness WHERE album_id = @Id",
        UpsertAlbum = """
            INSERT INTO plugin_music_album_loudness (album_id, integrated_lufs, true_peak_dbtp, track_count, analyzed_at)
            VALUES (@AlbumId, @IntegratedLufs, @TruePeakDbtp, @TrackCount, @AnalyzedAt)
            ON CONFLICT (album_id) DO UPDATE SET
                integrated_lufs = excluded.integrated_lufs, true_peak_dbtp = excluded.true_peak_dbtp,
                track_count = excluded.track_count, analyzed_at = excluded.analyzed_at
            """,
        IdsAsJson = false,
    };
}
