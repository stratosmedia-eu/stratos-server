// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Running;

/// <summary>Runs FFmpeg and ffprobe commands: the only way the server starts them (ENG-02).</summary>
public interface IFfmpegRunner
{
    /// <summary>
    /// Waits for a slot in the command's pool, runs the command with the FFmpeg found at start-up, and returns its
    /// output.
    /// </summary>
    /// <param name="command">The command, from <see cref="FfmpegCommandBuilder"/> or <see cref="FfprobeCommandBuilder"/>.</param>
    /// <param name="options">The limits and progress callback of this run, or <c>null</c> for the configured defaults.</param>
    /// <param name="cancellationToken">
    /// Token to stop the run. Canceling kills FFmpeg and any process it started before the method returns, so
    /// stopping a playback leaves no process behind.
    /// </param>
    /// <returns>
    /// The output when FFmpeg exits with 0. Otherwise <see cref="FfmpegErrors.Unavailable"/> (no FFmpeg),
    /// <see cref="FfmpegErrors.Busy"/> (no slot within <see cref="FfmpegRunOptions.SlotWait"/>),
    /// <see cref="FfmpegErrors.StartFailed"/>, <see cref="FfmpegErrors.TimedOut"/>, or
    /// <see cref="FfmpegErrors.Failed(int)"/> with the exit code. The end of FFmpeg's error output is logged, without
    /// job tokens.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default);
}
