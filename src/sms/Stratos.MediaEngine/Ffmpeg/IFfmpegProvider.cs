// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Gives the rest of the server the FFmpeg that was found at start-up.</summary>
public interface IFfmpegProvider
{
    /// <summary>
    /// Gets the discovery result. The first call runs the discovery; every later call returns the same
    /// cached result, so a missing FFmpeg is found out once and the server keeps running without it.
    /// </summary>
    /// <param name="cancellationToken">Token to stop waiting. The discovery itself continues for the other callers.</param>
    /// <returns>The cached result; never throws for a missing or broken FFmpeg.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<FfmpegDiscovery> GetAsync(CancellationToken cancellationToken = default);
}
