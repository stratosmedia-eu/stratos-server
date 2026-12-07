// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Runs a discovery command through <see cref="ProcessExecutor"/>: argument list, no shell, a 15 s limit, tree kill.</summary>
internal sealed class ProcessToolRunner : IToolRunner
{
    private const int MaxOutputChars = 4 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <inheritdoc/>
    public async Task<ToolOutput?> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var launch = new ProcessLaunch(executable, arguments) { Timeout = Timeout, MaxStandardOutputChars = MaxOutputChars };
        var run = await ProcessExecutor.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        return run is { Outcome: ProcessOutcome.Exited, ExitCode: { } exitCode } ? new ToolOutput(exitCode, run.StandardOutput) : null;
    }
}
