// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// The time the calling thread has spent on a CPU (GAPS #53). Unlike wall-clock time it does not grow when the machine is
/// busy with other test projects and the thread waits for a core, so the work of a regular expression is measured, not
/// the load. Linux reads the scheduler's per-thread run time; where that is not available (Windows, macOS) it falls back
/// to the wall clock, and the test keeps its repeated measurements and generous limits for that case.
/// </summary>
internal static class ThreadCpuClock
{
    private const string SchedStatPath = "/proc/thread-self/schedstat";

    private static readonly bool _perThread = OperatingSystem.IsLinux() && TryReadNanoseconds(out _);

    /// <summary>Gets a point in time to subtract from another: CPU time of this thread in ticks of <see cref="Stopwatch"/>.</summary>
    /// <returns>The reading; only differences of two readings taken on the same thread mean anything.</returns>
    public static long Now() =>
        _perThread && TryReadNanoseconds(out var nanoseconds)
            ? nanoseconds * Stopwatch.Frequency / 1_000_000_000L
            : Stopwatch.GetTimestamp();

    /// <summary>Gets the time between two readings from <see cref="Now"/>.</summary>
    /// <param name="start">The earlier reading.</param>
    /// <param name="end">The later reading.</param>
    /// <returns>The elapsed time.</returns>
    public static TimeSpan Between(long start, long end) => TimeSpan.FromSeconds((end - start) / (double)Stopwatch.Frequency);

    // The first field of schedstat is the time this thread has run on a CPU, in nanoseconds.
    private static bool TryReadNanoseconds(out long nanoseconds)
    {
        nanoseconds = 0;
        try
        {
            var line = File.ReadAllText(SchedStatPath);
            var end = line.IndexOf(' ', StringComparison.Ordinal);
            return end > 0 && long.TryParse(line.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out nanoseconds);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
