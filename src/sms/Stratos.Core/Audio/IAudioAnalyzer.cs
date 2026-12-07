// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Audio;

/// <summary>The EBU R128 loudness of one audio file (MUS-04).</summary>
/// <param name="IntegratedLufs">The integrated loudness in LUFS (−70 or lower for silence).</param>
/// <param name="LoudnessRangeLu">The loudness range in LU.</param>
/// <param name="TruePeakDbtp">The highest true peak in dBTP, or <c>null</c> when the measurement did not report it.</param>
/// <param name="DurationMs">The length of the audio that was measured, in milliseconds.</param>
public sealed record LoudnessMeasurement(double IntegratedLufs, double LoudnessRangeLu, double? TruePeakDbtp, long DurationMs);

/// <summary>Measures audio files with the media engine, so that plugins need no reference to it (MUS-04).</summary>
public interface IAudioAnalyzer
{
    /// <summary>Measures the EBU R128 loudness of an item's first audio stream.</summary>
    /// <param name="itemId">The item (a track).</param>
    /// <param name="cancellationToken">Token to cancel the measurement.</param>
    /// <returns>The measurement, or the error when the item, its root or its audio cannot be read.</returns>
    Task<Result<LoudnessMeasurement>> MeasureLoudnessAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Computes the waveform peaks of an item's first audio stream.</summary>
    /// <param name="itemId">The item (a track).</param>
    /// <param name="peakCount">How many buckets to return.</param>
    /// <param name="cancellationToken">Token to cancel the computation.</param>
    /// <returns>
    /// <paramref name="peakCount"/> bytes, one per equal slice of the track: 0 for silence up to 255 for a full-scale sample,
    /// or the error when the item, its root or its audio cannot be read.
    /// </returns>
    Task<Result<byte[]>> ComputeWaveformAsync(Guid itemId, int peakCount, CancellationToken cancellationToken = default);
}
