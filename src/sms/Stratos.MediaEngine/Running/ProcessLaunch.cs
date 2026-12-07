// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>What <see cref="ProcessExecutor"/> starts, and the limits of the run.</summary>
/// <param name="Executable">The program's path (or a name the system finds on the <c>PATH</c>).</param>
/// <param name="Arguments">The arguments, each passed by itself.</param>
internal sealed record ProcessLaunch(string Executable, IReadOnlyList<string> Arguments)
{
    /// <summary>Gets the time after which the process tree is killed; <c>null</c>, zero, or infinite for none.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Gets how many characters of standard output are kept; the rest is read and dropped.</summary>
    public int MaxStandardOutputChars { get; init; } = 16 * 1024 * 1024;

    /// <summary>Gets how many characters of the end of the error output are kept.</summary>
    public int StandardErrorTailChars { get; init; } = 16 * 1024;

    /// <summary>Gets a callback that receives standard output line by line instead of keeping it (progress), or <c>null</c>.</summary>
    public Action<string>? OnStandardOutputLine { get; init; }

    /// <summary>Gets environment variables to set for the process, on top of the server's own; <c>null</c> for none.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>Gets a callback that receives the process ID once it runs (tests use it to check that it is gone), or <c>null</c>.</summary>
    public Action<int>? OnStarted { get; init; }

    /// <summary>Gets whether the process should run at lower OS priority (nice 10 / below normal, TRK-05.3).</summary>
    public bool LowPriority { get; init; }
}
