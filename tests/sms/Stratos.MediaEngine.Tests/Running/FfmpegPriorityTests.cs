// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests ambient and process-level low OS priority for background analysis FFmpeg runs (TRK-05.3).</summary>
public sealed class FfmpegPriorityTests
{
    /// <summary>Gets whether the nice value can be read from <c>/proc</c> (the test below is skipped elsewhere).</summary>
    public static bool IsLinux => OperatingSystem.IsLinux();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that <see cref="FfmpegExecutionPriority.BeginLowPriority"/> sets and restores ambient state across awaits and nested scopes.</summary>
    [Fact]
    public async Task BeginLowPriority_NestedAndAsync_RestoresPreviousState()
    {
        FfmpegExecutionPriority.IsLowPriority.Should().BeFalse();

        using (FfmpegExecutionPriority.BeginLowPriority())
        {
            FfmpegExecutionPriority.IsLowPriority.Should().BeTrue();
            await Task.Yield();
            FfmpegExecutionPriority.IsLowPriority.Should().BeTrue();

            using (FfmpegExecutionPriority.BeginLowPriority())
            {
                FfmpegExecutionPriority.IsLowPriority.Should().BeTrue();
            }

            FfmpegExecutionPriority.IsLowPriority.Should().BeTrue();
        }

        FfmpegExecutionPriority.IsLowPriority.Should().BeFalse();
    }

    /// <summary>Verifies that <see cref="ProcessExecutor"/> applies BelowNormal priority (nice 10 on Linux) when <see cref="ProcessLaunch.LowPriority"/> is set.</summary>
    [Fact(SkipUnless = nameof(IsLinux), Skip = "Reads the nice value from /proc, which only Linux has.")]
    public async Task ProcessExecutor_LowPriorityTrue_AppliesLowerOsPriority()
    {
        // Arrange: start a short-lived process and read its nice value from /proc/<pid>/stat (field 19, 1-based) in OnStarted.
        // If the test runner itself was started with nice > 10 (e.g. nice -n 19), Linux unprivileged setpriority keeps the higher nice value.
        var parentNice = ReadLinuxNice(Environment.ProcessId) ?? 0;
        int? observedNice = null;
        var launch = new ProcessLaunch("/bin/sleep", ["0.3"])
        {
            LowPriority = true,
            OnStarted = pid => observedNice = ReadLinuxNice(pid),
        };

        // Act
        var run = await ProcessExecutor.RunAsync(launch, Cancel);

        // Assert
        run.Outcome.Should().Be(ProcessOutcome.Exited);
        run.ExitCode.Should().Be(0);
        observedNice.Should().Be(Math.Max(10, parentNice));
    }

    private static int? ReadLinuxNice(int pid)
    {
        var path = $"/proc/{pid}/stat";
        if (!File.Exists(path))
        {
            return null;
        }

        var text = File.ReadAllText(path);
        var closeParen = text.LastIndexOf(')');
        if (closeParen < 0 || closeParen + 2 >= text.Length)
        {
            return null;
        }

        // After ") ", field 3 is index 0, so field 19 (nice) is index 16.
        var fields = text[(closeParen + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length > 16 && int.TryParse(fields[16], CultureInfo.InvariantCulture, out var nice) ? nice : null;
    }
}
