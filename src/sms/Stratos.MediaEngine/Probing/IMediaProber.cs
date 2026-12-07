// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Probing;

/// <summary>Reads the streams, chapters, and running time of a media file with ffprobe (ENG-03).</summary>
public interface IMediaProber
{
    /// <summary>Probes one input.</summary>
    /// <param name="input">The file or loopback URL to read.</param>
    /// <param name="cancellationToken">Token to cancel the probe. ffprobe is stopped before the method returns.</param>
    /// <returns>
    /// What the file contains, or the runner's error: <see cref="FfmpegErrors.Unavailable"/> (no FFmpeg on the server, so
    /// callers skip probing), <see cref="FfmpegErrors.Busy"/>, <see cref="FfmpegErrors.TimedOut"/>, or
    /// <see cref="FfmpegErrors.Failed(int)"/> when ffprobe cannot read the file or its output is not usable.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<MediaInfo>> ProbeAsync(MediaInput input, CancellationToken cancellationToken = default);
}
