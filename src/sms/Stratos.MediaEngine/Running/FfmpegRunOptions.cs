// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;

namespace Stratos.MediaEngine.Running;

/// <summary>The settings of one run of <see cref="IFfmpegRunner"/>.</summary>
public sealed record FfmpegRunOptions
{
    /// <summary>
    /// Gets the time limit of the run, from the start of the process; <c>null</c> for the configured default of the
    /// pool (<see cref="FfmpegRunnerOptions"/>), <see cref="Timeout.InfiniteTimeSpan"/> for none.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Gets how long to wait for a free slot before giving up with <c>ffmpeg.busy</c>; <c>null</c> to wait until canceled.</summary>
    public TimeSpan? SlotWait { get; init; }

    /// <summary>
    /// Gets the receiver of progress reports, or <c>null</c>. Used only when the command was built with
    /// <c>WithProgress()</c>; the reports arrive on the thread that reads FFmpeg's output.
    /// </summary>
    public IProgress<FfmpegProgress>? Progress { get; init; }

    /// <summary>Gets whether FFmpeg is called directly, without <c>sme</c> in front (a retry after an <c>sme</c> run failed).</summary>
    public bool DirectFfmpeg { get; init; }

    /// <summary>Gets the log level for failed runs; <see langword="null"/> keeps the usual warning level.</summary>
    public LogLevel? FailureLogLevel { get; init; }

    /// <summary>
    /// Gets whether to run the process at lower OS priority (nice 10 / below normal, TRK-05.3).
    /// When <see langword="null"/>, inherits <see cref="FfmpegExecutionPriority.IsLowPriority"/>.
    /// </summary>
    public bool? LowPriority { get; init; }
}
