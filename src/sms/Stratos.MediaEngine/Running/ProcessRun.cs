// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>How a run of <see cref="ProcessExecutor"/> ended.</summary>
/// <param name="Outcome">Started and exited, timed out, or not started.</param>
/// <param name="ExitCode">The exit code when <paramref name="Outcome"/> is <see cref="ProcessOutcome.Exited"/>, else <c>null</c>.</param>
/// <param name="StandardOutput">The standard output that was kept (empty when it went to a line callback).</param>
/// <param name="StandardOutputTruncated">Whether standard output was longer than the limit, or broke off.</param>
/// <param name="StandardErrorTail">The end of the error output.</param>
internal sealed record ProcessRun(ProcessOutcome Outcome, int? ExitCode, string StandardOutput, bool StandardOutputTruncated, string StandardErrorTail)
{
    /// <summary>Gets the result for a program that could not be started.</summary>
    public static ProcessRun NotStarted { get; } = new(ProcessOutcome.NotStarted, null, string.Empty, false, string.Empty);
}

/// <summary>The ways a run of <see cref="ProcessExecutor"/> ends without the caller canceling it.</summary>
internal enum ProcessOutcome
{
    /// <summary>The process ran and exited by itself.</summary>
    Exited,

    /// <summary>The time limit ran out; the process tree was killed.</summary>
    TimedOut,

    /// <summary>The program could not be started (missing, not executable).</summary>
    NotStarted,
}
