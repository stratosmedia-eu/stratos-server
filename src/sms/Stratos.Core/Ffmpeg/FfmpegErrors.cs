// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Ffmpeg;

/// <summary>
/// The errors of an FFmpeg or ffprobe run (the media engine's process runner, ENG-02). Codes start with <c>ffmpeg.</c>.
/// </summary>
/// <remarks>
/// The messages never contain FFmpeg's own output: it may name a loopback URL with a job token (D-11). The runner
/// logs that output, with such values removed.
/// </remarks>
public static class FfmpegErrors
{
    /// <summary>The code of <see cref="Failed(int)"/>. Compare with this, because the exit code varies.</summary>
    public const string FailedCode = "ffmpeg.failed";

    /// <summary>The key of the exit code in the <see cref="Error.Extensions"/> of <see cref="Failed(int)"/>.</summary>
    public const string ExitCodeExtension = "exitCode";

    /// <summary>Gets the error for a server without a working FFmpeg (ENG-01 found none), so nothing can be probed or transcoded.</summary>
    public static Error Unavailable { get; } = Error.Unprocessable(
        "ffmpeg.unavailable",
        "FFmpeg is not available on this server.");

    /// <summary>Gets the error for an FFmpeg executable that was found at start-up but could not be started now.</summary>
    public static Error StartFailed { get; } = Error.Unexpected(
        "ffmpeg.startFailed",
        "FFmpeg could not be started.");

    /// <summary>Gets the error for a run that took longer than its time limit; the process and its children were stopped.</summary>
    public static Error TimedOut { get; } = Error.Unexpected(
        "ffmpeg.timedOut",
        "FFmpeg took too long and was stopped.");

    /// <summary>Gets the error for a run that waited too long for a free slot (the limit of parallel probes or transcodes).</summary>
    public static Error Busy { get; } = Error.Unexpected(
        "ffmpeg.busy",
        "The server is busy with other FFmpeg work. Try again later.");

    /// <summary>Creates the error for a run that ended with an exit code other than 0.</summary>
    /// <param name="exitCode">FFmpeg's exit code, kept as the <see cref="ExitCodeExtension"/> extension.</param>
    /// <returns>An error with the code <see cref="FailedCode"/>.</returns>
    /// <remarks>FFmpeg's exit codes do not tell causes apart reliably (1 for most errors, 254 for a missing input in FFmpeg but 1 in ffprobe).</remarks>
    public static Error Failed(int exitCode) => new(
        FailedCode,
        "FFmpeg could not process the media.",
        ErrorKind.Unexpected,
        new Dictionary<string, object> { [ExitCodeExtension] = exitCode });
}
