// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Probing;

/// <summary>Measures the bitrate of a video stream from its packet sizes, for a file that states none (ENG-04).</summary>
public interface IVideoBitrateMeter
{
    /// <summary>Measures one video stream over a few short windows spread across the file.</summary>
    /// <param name="input">The file or loopback URL to read.</param>
    /// <param name="streamIndex">The index of the video stream inside the file.</param>
    /// <param name="durationMs">The running time, which places the windows; <c>null</c> when unknown (only the start is read).</param>
    /// <param name="cancellationToken">Token to cancel the run.</param>
    /// <returns>
    /// The rate in bits per second; <see cref="Stratos.Core.Ffmpeg.FfmpegErrors.FailedCode"/> when ffprobe fails or reports too
    /// few packets to tell; otherwise the runner's error.
    /// </returns>
    Task<Result<long>> MeasureAsync(MediaInput input, int streamIndex, long? durationMs, CancellationToken cancellationToken = default);
}
