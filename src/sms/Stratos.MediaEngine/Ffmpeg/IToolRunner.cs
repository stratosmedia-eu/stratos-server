// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Runs an executable to completion and returns its standard output.</summary>
/// <remarks>
/// The discovery's own seam: it runs the three or four short, fixed commands of discovery before the toolchain is
/// known, so it cannot go through <c>IFfmpegRunner</c> (which needs the toolchain). Both start processes through the
/// same <c>ProcessExecutor</c>.
/// </remarks>
internal interface IToolRunner
{
    /// <summary>Starts the executable with an argument list and waits for it.</summary>
    /// <param name="executable">The executable path or name.</param>
    /// <param name="arguments">The arguments, passed one by one and never joined into a command line.</param>
    /// <param name="cancellationToken">Token to cancel the run.</param>
    /// <returns>The exit code and standard output, or <c>null</c> when the process could not be started or timed out.</returns>
    Task<ToolOutput?> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>What a finished tool printed.</summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="StandardOutput">The captured standard output, limited in size.</param>
internal sealed record ToolOutput(int ExitCode, string StandardOutput);
