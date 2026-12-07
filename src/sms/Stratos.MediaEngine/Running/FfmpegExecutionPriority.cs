// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>
/// Tracks an ambient low-priority scope for background analysis jobs (TRK-05.3).
/// When active, <see cref="IFfmpegRunner"/> runs child processes at below-normal OS priority (nice 10 on Unix,
/// <see cref="System.Diagnostics.ProcessPriorityClass.BelowNormal"/> on Windows) unless explicitly overridden in
/// <see cref="FfmpegRunOptions.LowPriority"/>.
/// </summary>
public static class FfmpegExecutionPriority
{
    private static readonly AsyncLocal<bool> LowPriorityFlag = new();

    /// <summary>Gets a value indicating whether the current async execution flow requests low OS priority for FFmpeg.</summary>
    public static bool IsLowPriority => LowPriorityFlag.Value;

    /// <summary>Enters a low-priority scope for the current async flow until the returned handle is disposed.</summary>
    /// <returns>A disposable handle that restores the previous priority state.</returns>
    public static IDisposable BeginLowPriority()
    {
        var previous = LowPriorityFlag.Value;
        LowPriorityFlag.Value = true;
        return new Scope(previous);
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            LowPriorityFlag.Value = previous;
        }
    }
}
