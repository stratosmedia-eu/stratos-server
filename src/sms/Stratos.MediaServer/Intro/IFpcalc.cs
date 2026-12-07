// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Intro;

/// <summary>A Chromaprint fingerprint as <c>fpcalc -raw</c> prints it.</summary>
/// <param name="Points">The 32-bit sub-fingerprints, about eight per second of audio.</param>
/// <param name="DurationSeconds">The audio length <c>fpcalc</c> reports.</param>
public sealed record Fingerprint(IReadOnlyList<uint> Points, double DurationSeconds);

/// <summary>Runs <c>fpcalc</c> (Chromaprint) as a subprocess (INTRO-01), with an argument list and no shell, like FFmpeg.</summary>
public interface IFpcalc
{
    /// <summary>Gets whether <c>fpcalc</c> was found. When it was not, intro detection is off and the health check says so.</summary>
    /// <returns><c>true</c> when an executable <c>fpcalc</c> exists.</returns>
    bool IsAvailable();

    /// <summary>Fingerprints the start of an audio file.</summary>
    /// <param name="audioFile">The absolute path of a local audio file (any format FFmpeg reads).</param>
    /// <param name="lengthSeconds">How many seconds from the start of the file to fingerprint.</param>
    /// <param name="cancellationToken">Token to cancel the run; the process is killed.</param>
    /// <returns>The fingerprint, or <see cref="IntroErrors.FpcalcMissing"/> / <see cref="IntroErrors.FpcalcFailed"/>.</returns>
    Task<Result<Fingerprint>> FingerprintAsync(string audioFile, int lengthSeconds, CancellationToken cancellationToken = default);
}
