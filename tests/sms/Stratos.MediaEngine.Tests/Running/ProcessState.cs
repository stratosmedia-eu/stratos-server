// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tells whether a process is gone, for the kill tests.</summary>
internal static class ProcessState
{
    /// <summary>Waits until a process has ended.</summary>
    /// <param name="pid">The process ID.</param>
    /// <param name="cancellationToken">Token to stop waiting.</param>
    /// <returns><c>true</c> when it ended within five seconds.</returns>
    /// <remarks>On Linux a killed process may stay a zombie until its parent reaps it; a zombie runs no code and counts as gone.</remarks>
    public static async Task<bool> WaitUntilGoneAsync(int pid, CancellationToken cancellationToken)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (IsGone(pid))
            {
                return true;
            }

            await Task.Delay(50, cancellationToken);
        }

        return IsGone(pid);
    }

    /// <summary>Tells whether a process is running now.</summary>
    /// <param name="pid">The process ID.</param>
    /// <returns><c>true</c> when it runs and is not a zombie.</returns>
    public static bool IsRunning(int pid) => !IsGone(pid);

    private static bool IsGone(int pid)
    {
        if (OperatingSystem.IsLinux())
        {
            var stat = $"/proc/{pid}/stat";
            try
            {
                var text = File.ReadAllText(stat);

                // The state follows the command name in parentheses, which may itself contain spaces.
                var state = text[(text.LastIndexOf(')') + 2)..][0];
                return state is 'Z' or 'X';
            }
            catch (IOException)
            {
                return true;
            }
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
