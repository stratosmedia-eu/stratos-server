// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Stratos.MediaEngine.Running;

/// <summary>
/// Starts a program with an argument list, reads its output within limits, and stops it with all its children when
/// the caller cancels or the time is up. The one place in the media engine that starts processes.
/// </summary>
/// <remarks>
/// No shell is ever involved: <see cref="ProcessStartInfo.UseShellExecute"/> is off and every argument goes into
/// <see cref="ProcessStartInfo.ArgumentList"/> by itself, so the operating system hands it to the program unchanged.
/// </remarks>
internal static class ProcessExecutor
{
    // The child must not send a loopback request through a proxy of the server's environment (D-11): the proxy
    // would see the job token, and the request would not reach the server.
    private static readonly string[] ProxyVariables = ["http_proxy", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY"];

    private static readonly TimeSpan KillGrace = TimeSpan.FromSeconds(10);

    /// <summary>Runs a program to its end, its time limit, or the caller's cancellation.</summary>
    /// <param name="launch">What to start, and the limits.</param>
    /// <param name="cancellationToken">Token to stop the program; it is killed with its children before this throws.</param>
    /// <returns>How the run ended, with the output that was kept.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled; the process tree is already killed.</exception>
    public static async Task<ProcessRun> RunAsync(ProcessLaunch launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launch);
        cancellationToken.ThrowIfCancellationRequested();

        using var process = new Process { StartInfo = CreateStartInfo(launch) };
        try
        {
            if (!process.Start())
            {
                return ProcessRun.NotStarted;
            }
        }
        catch (Win32Exception)
        {
            return ProcessRun.NotStarted;
        }

        if (launch.LowPriority)
        {
            ApplyLowPriority(process);
        }

        launch.OnStarted?.Invoke(process.Id);
        CloseInput(process);

        var output = launch.OnStandardOutputLine is { } onLine
            ? ReadLinesAsync(process.StandardOutput, onLine)
            : ReadLimitedAsync(process.StandardOutput, launch.MaxStandardOutputChars);
        var errorTail = new TextTail(launch.StandardErrorTailChars);
        var error = ReadTailAsync(process.StandardError, errorTail);

        using var timeout = new CancellationTokenSource();
        if (launch.Timeout is { } limit && limit > TimeSpan.Zero && limit != Timeout.InfiniteTimeSpan)
        {
            timeout.CancelAfter(limit);
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);

            // A child that outlives the program may still hold the pipes open; the same limits apply to that wait.
            await Task.WhenAll(output, error).WaitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            await KillAsync(process, output, error).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new ProcessRun(ProcessOutcome.TimedOut, null, string.Empty, false, errorTail.ToString());
        }

        var (text, truncated) = await output.ConfigureAwait(false);
        return new ProcessRun(ProcessOutcome.Exited, process.ExitCode, text, truncated, errorTail.ToString());
    }

    /// <summary>Creates the start information: argument list, redirected pipes in UTF-8, no window, no proxy.</summary>
    /// <param name="launch">What to start.</param>
    /// <returns>The start information.</returns>
    internal static ProcessStartInfo CreateStartInfo(ProcessLaunch launch)
    {
        var startInfo = new ProcessStartInfo(launch.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in launch.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var variable in ProxyVariables)
        {
            startInfo.Environment.Remove(variable);
        }

        foreach (var (name, value) in launch.Environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        return startInfo;
    }

    // Standard input is redirected and closed at once, so a program that reads it (FFmpeg's 'q' key) sees its end
    // instead of the server's console.
    private static void CloseInput(Process process)
    {
        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program has already exited and closed its end of the pipe; there is nothing left to close.
            return;
        }
    }

    // Sets BelowNormal priority (nice +10 on Linux/macOS, BELOW_NORMAL_PRIORITY_CLASS on Windows) so playback and
    // interactive workloads come first (TRK-05.3).
    private static void ApplyLowPriority(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or PlatformNotSupportedException)
        {
            // The process already exited, or the platform/sandbox does not allow changing priority; keep running normally.
        }
    }

    private static async Task KillAsync(Process process, Task output, Task error)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It exited between the wait and the kill: the tree is gone already, apart from children that left it.
            return;
        }
        catch (Win32Exception)
        {
            // The system refused to stop it (it is exiting, or a child belongs to another user). The wait below is
            // bounded, so the caller is not held up by it.
        }

        try
        {
            await Task.WhenAll(process.WaitForExitAsync(CancellationToken.None), output, error)
                .WaitAsync(KillGrace)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A child that left the tree may still hold the pipes; the readers end when it does.
            return;
        }
    }

    private static async Task<(string Text, bool Truncated)> ReadLimitedAsync(StreamReader reader, int maxChars)
    {
        var builder = new StringBuilder();
        var truncated = false;
        var buffer = new char[8192];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                // Keep draining so the child never blocks on a full pipe, but stop storing at the limit.
                var room = maxChars - builder.Length;
                if (read > room)
                {
                    truncated = true;
                }

                builder.Append(buffer, 0, Math.Clamp(room, 0, read));
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The pipe broke when the process was killed (or was closed after the kill's grace period); what arrived
            // before is all there is.
            truncated = true;
        }

        return (builder.ToString(), truncated);
    }

    private static async Task<(string Text, bool Truncated)> ReadLinesAsync(StreamReader reader, Action<string> onLine)
    {
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                onLine(line);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The pipe broke when the process was killed (or was closed after the kill's grace period); the lines
            // before it were handed on.
            return (string.Empty, true);
        }

        return (string.Empty, false);
    }

    private static async Task ReadTailAsync(StreamReader reader, TextTail tail)
    {
        var buffer = new char[4096];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                tail.Append(buffer.AsSpan(0, read));
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The pipe broke when the process was killed (or was closed after the kill's grace period); the tail
            // keeps what arrived.
            return;
        }
    }
}
