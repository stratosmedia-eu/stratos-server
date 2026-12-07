// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>
/// Tests the process executor with the POSIX shell as a stand-in child: it can count its arguments and start
/// children of its own. The shell is the test's tool only; the executor itself never uses one.
/// </summary>
public sealed class ProcessExecutorTests : IDisposable
{
    private const string Shell = "/bin/sh";

    private readonly string _directory = Directory.CreateTempSubdirectory("stratos-executor-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Verifies that hostile texts reach the child as one argument each, byte for byte, and run nothing.</summary>
    [Fact]
    public async Task RunAsync_HostileArguments_ArriveAsOneLiteralArgumentEach()
    {
        // Arrange
        SkipUnlessShell();
        var canary = Path.Combine(_directory, "canary");
        await File.WriteAllTextAsync(canary, "still here", TestContext.Current.CancellationToken);
        string[] hostile =
        [
            $"\"; rm -rf {_directory}; echo \"",
            $"$(rm -rf {_directory})",
            $"`rm -rf {_directory}`",
            "-i",
            "a b\nc\td",
            "'single' \"double\" \\back",
            "; | & > < *",
        ];

        // printf writes each argument it gets on a line of its own, between markers; "$#" is their number.
        var launch = new ProcessLaunch(Shell, ["-c", "echo \"$#\"; for a in \"$@\"; do printf '<%s>\\n' \"$a\"; done", "sh", .. hostile]);

        // Act
        var run = await ProcessExecutor.RunAsync(launch, TestContext.Current.CancellationToken);

        // Assert
        run.Outcome.Should().Be(ProcessOutcome.Exited);
        run.ExitCode.Should().Be(0);
        var expected = $"{hostile.Length}\n" + string.Concat(hostile.Select(argument => $"<{argument}>\n"));
        run.StandardOutput.Should().Be(expected);
        File.Exists(canary).Should().BeTrue();
    }

    /// <summary>Verifies that canceling kills the child and its children, and that the call throws only after that.</summary>
    [Fact]
    public async Task RunAsync_Canceled_KillsWholeProcessTree()
    {
        // Arrange
        SkipUnlessShell();
        var (launch, pids) = TreeLaunch();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act
        var running = ProcessExecutor.RunAsync(launch, cancel.Token);
        var children = await ReadChildrenAsync(TestContext.Current.CancellationToken);
        children.Should().AllSatisfy(child => ProcessState.IsRunning(child).Should().BeTrue());
        await cancel.CancelAsync();
        var act = () => running;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        (await ProcessState.WaitUntilGoneAsync(pids.Single(), TestContext.Current.CancellationToken)).Should().BeTrue("the shell itself is killed");
        foreach (var child in children)
        {
            (await ProcessState.WaitUntilGoneAsync(child, TestContext.Current.CancellationToken)).Should().BeTrue("its children are killed too");
        }
    }

    /// <summary>Verifies that the time limit kills the tree and ends with <see cref="ProcessOutcome.TimedOut"/> and the error output so far.</summary>
    [Fact]
    public async Task RunAsync_TimeLimit_KillsTreeAndReportsTimeout()
    {
        // Arrange
        SkipUnlessShell();
        var (launch, _) = TreeLaunch();
        launch = launch with { Timeout = TimeSpan.FromSeconds(1) };
        var watch = Stopwatch.StartNew();

        // Act
        var run = await ProcessExecutor.RunAsync(launch, TestContext.Current.CancellationToken);
        var children = await ReadChildrenAsync(TestContext.Current.CancellationToken);

        // Assert
        run.Outcome.Should().Be(ProcessOutcome.TimedOut);
        run.ExitCode.Should().BeNull();
        run.StandardErrorTail.Should().Contain("started");
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20));
        foreach (var child in children)
        {
            (await ProcessState.WaitUntilGoneAsync(child, TestContext.Current.CancellationToken)).Should().BeTrue();
        }
    }

    /// <summary>Verifies that only the end of a long error output is kept and the standard output stops at its limit, while the child still finishes.</summary>
    [Fact]
    public async Task RunAsync_LongOutput_KeepsBoundedOutputAndErrorTail()
    {
        // Arrange
        SkipUnlessShell();
        var script = "i=0; while [ $i -lt 20000 ]; do echo \"line $i\"; echo \"err $i\" >&2; i=$((i+1)); done; echo end-of-errors >&2";
        var launch = new ProcessLaunch(Shell, ["-c", script]) { MaxStandardOutputChars = 1000, StandardErrorTailChars = 200 };

        // Act
        var run = await ProcessExecutor.RunAsync(launch, TestContext.Current.CancellationToken);

        // Assert
        run.ExitCode.Should().Be(0);
        run.StandardOutput.Should().HaveLength(1000).And.StartWith("line 0\n");
        run.StandardOutputTruncated.Should().BeTrue();
        run.StandardErrorTail.Should().HaveLength(200).And.EndWith("err 19999\nend-of-errors\n");
    }

    /// <summary>Verifies that a program that does not exist is reported, not thrown.</summary>
    [Fact]
    public async Task RunAsync_MissingProgram_ReturnsNotStarted()
    {
        // Arrange
        var launch = new ProcessLaunch(Path.Combine(_directory, "no-such-program"), []);

        // Act
        var run = await ProcessExecutor.RunAsync(launch, TestContext.Current.CancellationToken);

        // Assert
        run.Outcome.Should().Be(ProcessOutcome.NotStarted);
    }

    /// <summary>Verifies the start information: no shell, the argument list as given, and no proxy for loopback requests.</summary>
    [Fact]
    public void CreateStartInfo_Always_UsesArgumentListWithoutShellOrProxy()
    {
        // Arrange
        var launch = new ProcessLaunch("ffmpeg", ["-i", "file:/a b/\"c\".mkv"]);

        // Act
        var info = ProcessExecutor.CreateStartInfo(launch);

        // Assert
        info.UseShellExecute.Should().BeFalse();
        info.Arguments.Should().BeEmpty();
        info.ArgumentList.Should().Equal("-i", "file:/a b/\"c\".mkv");
        info.Environment.Keys.Should().NotContain(["http_proxy", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY"]);
    }

    /// <summary>Verifies that standard output can go line by line to a callback instead of being kept.</summary>
    [Fact]
    public async Task RunAsync_LineCallback_HandsOnEachLine()
    {
        // Arrange
        SkipUnlessShell();
        var lines = new List<string>();
        var launch = new ProcessLaunch(Shell, ["-c", "echo frame=1; echo progress=continue; echo progress=end"]) { OnStandardOutputLine = lines.Add };

        // Act
        var run = await ProcessExecutor.RunAsync(launch, TestContext.Current.CancellationToken);

        // Assert
        run.StandardOutput.Should().BeEmpty();
        lines.Should().Equal("frame=1", "progress=continue", "progress=end");
    }

    private static void SkipUnlessShell() =>
        Assert.SkipUnless(!OperatingSystem.IsWindows() && File.Exists(Shell), "These tests use /bin/sh as a stand-in child process; it is not present on this system.");

    // A shell that starts two sleeping children, writes their IDs to a file, and waits for them.
    private (ProcessLaunch Launch, List<int> Pids) TreeLaunch()
    {
        var pids = new List<int>();
        var file = Path.Combine(_directory, "children");
        var script = "sleep 300 & a=$!; sleep 300 & b=$!; echo started >&2; echo \"$a $b\" > \"$1.tmp\"; mv \"$1.tmp\" \"$1\"; wait";
        return (new ProcessLaunch(Shell, ["-c", script, "sh", file]) { OnStarted = pids.Add }, pids);
    }

    private async Task<int[]> ReadChildrenAsync(CancellationToken cancellationToken)
    {
        var file = Path.Combine(_directory, "children");
        var deadline = Stopwatch.StartNew();
        while (!File.Exists(file))
        {
            deadline.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "the shell writes its children's IDs at once");
            await Task.Delay(20, cancellationToken);
        }

        var text = await File.ReadAllTextAsync(file, cancellationToken);
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    }
}
