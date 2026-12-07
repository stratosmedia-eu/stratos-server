// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Analysis;

/// <summary>What the analysis job measured for one track (MUS-04).</summary>
/// <param name="TrackId">The track.</param>
/// <param name="AnalysisKey">Identifies the file the numbers are from; another key means the file changed.</param>
/// <param name="DurationMs">The length of the measured audio.</param>
/// <param name="IntegratedLufs">The integrated loudness (EBU R128) in LUFS.</param>
/// <param name="LoudnessRangeLu">The loudness range in LU.</param>
/// <param name="TruePeakDbtp">The true peak in dBTP, or <c>null</c> when unknown.</param>
/// <param name="WaveformPeaks">One byte per bucket: 0 for silence up to 255 for a full-scale sample.</param>
/// <param name="AnalyzedAt">When the track was measured.</param>
public sealed record TrackAnalysis(
    Guid TrackId,
    string AnalysisKey,
    long DurationMs,
    double IntegratedLufs,
    double LoudnessRangeLu,
    double? TruePeakDbtp,
    byte[] WaveformPeaks,
    DateTimeOffset AnalyzedAt);

/// <summary>The loudness of a whole album (MUS-04).</summary>
/// <param name="AlbumId">The album.</param>
/// <param name="IntegratedLufs">The album's integrated loudness in LUFS.</param>
/// <param name="TruePeakDbtp">The highest true peak of its tracks in dBTP, or <c>null</c> when unknown.</param>
/// <param name="TrackCount">How many tracks it was worked out from.</param>
/// <param name="AnalyzedAt">When it was worked out.</param>
public sealed record AlbumLoudness(Guid AlbumId, double IntegratedLufs, double? TruePeakDbtp, int TrackCount, DateTimeOffset AnalyzedAt)
{
    /// <summary>
    /// Works out an album's loudness from its tracks: the mean of their energy (10^(LUFS/10)) weighted by length, back in LUFS.
    /// </summary>
    /// <param name="albumId">The album.</param>
    /// <param name="tracks">All the album's analysed tracks. Must not be empty.</param>
    /// <param name="analyzedAt">The time to record.</param>
    /// <returns>The album loudness.</returns>
    /// <remarks>
    /// This equals R128's programme loudness when every track is stationary and none is more than 10 LU below the mean (the
    /// relative gate); it is the usual ReplayGain-style approximation, and avoids decoding the album a second time.
    /// </remarks>
    public static AlbumLoudness From(Guid albumId, IReadOnlyCollection<TrackAnalysis> tracks, DateTimeOffset analyzedAt)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        ArgumentOutOfRangeException.ThrowIfZero(tracks.Count);

        if (tracks.Any(track => track.DurationMs <= 0
            || !double.IsFinite(track.IntegratedLufs)
            || !double.IsFinite(track.LoudnessRangeLu)
            || track.TruePeakDbtp is { } peak && !double.IsFinite(peak)))
        {
            throw new ArgumentOutOfRangeException(nameof(tracks), "Track durations must be positive and loudness values must be finite.");
        }

        var totalMs = tracks.Sum(track => (double)track.DurationMs);
        var energy = tracks.Sum(track => track.DurationMs * Math.Pow(10, track.IntegratedLufs / 10)) / totalMs;
        if (!double.IsFinite(energy) || energy <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tracks), "The album loudness energy must be finite and positive.");
        }

        var peaks = tracks.Where(track => track.TruePeakDbtp is not null).Select(track => track.TruePeakDbtp!.Value).ToArray();
        return new AlbumLoudness(albumId, 10 * Math.Log10(energy), peaks.Length == 0 ? null : peaks.Max(), tracks.Count, analyzedAt);
    }
}
