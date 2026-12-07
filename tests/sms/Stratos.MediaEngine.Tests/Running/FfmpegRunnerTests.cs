// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stratos.Core.Ffmpeg;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the runner end to end with the real FFmpeg and ffprobe (skipped when they are not installed).</summary>
public sealed class FfmpegRunnerTests : IDisposable
{
    // A name with everything a shell or FFmpeg's option parser could misread: a leading '-', quotes, ';', '$( )',
    // back ticks, a new line, a tab, and an FFmpeg protocol-like 'http:' part.
    private const string HostileName = "-y \"; rm -rf ~; echo 'x' $(id) `id`\n-i\thttp: [x],y;z.mkv";

    private readonly string _directory = Directory.CreateTempSubdirectory("stratos-runner-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>
    /// Verifies the card's acceptance with the real tools: FFmpeg writes a file whose name starts with <c>-</c> and holds
    /// <c>"; rm -rf</c>, quotes, and a new line, and ffprobe reads it back under exactly that name.
    /// </summary>
    [Fact]
    public async Task RunAsync_HostileFileName_ReachesFfmpegAndFfprobeAsOneLiteralPath()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync();
        using var _ = limiter;
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory, HostileName);
        var canary = Path.Combine(_directory, "canary");
        await File.WriteAllTextAsync(canary, "still here", ct);

        // Act
        var written = await runner.RunAsync(TestClip(MediaOutput.ToFile(path)), cancellationToken: ct);
        var probed = await runner.RunAsync(new FfprobeCommandBuilder(MediaInput.FromFile(path)).ShowFormat().ShowStreams().Build(), cancellationToken: ct);

        // Assert
        written.IsSuccess.Should().BeTrue(written.IsFailure ? written.Error.ToString() : string.Empty);
        File.Exists(path).Should().BeTrue();
        Directory.GetFiles(_directory).Should().HaveCount(2, "FFmpeg wrote exactly the one file, and nothing was removed");
        File.Exists(canary).Should().BeTrue();
        probed.IsSuccess.Should().BeTrue(probed.IsFailure ? probed.Error.ToString() : string.Empty);
        using var json = JsonDocument.Parse(probed.Value.StandardOutput);
        json.RootElement.GetProperty("format").GetProperty("filename").GetString().Should().Be("file:" + path);
        json.RootElement.GetProperty("streams").GetArrayLength().Should().Be(1);
    }

    /// <summary>Verifies the filter graph escaping with the real FFmpeg: a value with every special character arrives unchanged.</summary>
    [Fact]
    public async Task RunAsync_FilterValueWithSpecials_ReachesFilterUnchanged()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync();
        using var _ = limiter;
        const string value = " it's a [test]: one, two; x\\y = z ";
        var graph = FilterGraph.Of(
            new Filter("metadata").With("mode", "add").With("key", "stratos").With("value", value),
            new Filter("metadata").With("mode", "print"));
        var command = new FfmpegCommandBuilder()
            .LogLevel(FfmpegLogLevel.Info)
            .GeneratedInput(FilterGraph.Of(new Filter("color").With("size", "16x16").With("duration", 0.04)))
            .Output(MediaOutput.Discard, output => output.VideoFilter(graph))
            .Build();

        // Act
        var result = await runner.RunAsync(command, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.StandardErrorTail.Should().Contain("stratos=" + value + "\n");
    }

    /// <summary>Verifies that canceling a long transcode kills FFmpeg before the call returns, and frees the slot.</summary>
    [Fact]
    public async Task RunAsync_Canceled_KillsFfmpegAndFreesSlot()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync();
        using var _ = limiter;
        var started = new TaskCompletionSource<int>();
        runner.OnStarted = started.SetResult;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act
        var running = runner.RunAsync(EndlessEncode(), cancellationToken: cancel.Token);
        var pid = await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var wasRunning = ProcessState.IsRunning(pid);
        await cancel.CancelAsync();
        var act = () => running;

        // Assert
        wasRunning.Should().BeTrue();
        await act.Should().ThrowAsync<OperationCanceledException>();
        (await ProcessState.WaitUntilGoneAsync(pid, TestContext.Current.CancellationToken)).Should().BeTrue();
        limiter.Running(FfmpegJobKind.Transcode).Should().Be(0);
    }

    /// <summary>Verifies that the time limit stops FFmpeg with <c>ffmpeg.timedOut</c>, and that progress arrives while it runs.</summary>
    [Fact]
    public async Task RunAsync_TimeLimit_ReturnsTimedOutAfterProgress()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync();
        using var _ = limiter;
        var reports = new List<FfmpegProgress>();
        var progress = new SynchronousProgress(reports);
        var options = new FfmpegRunOptions { Timeout = TimeSpan.FromSeconds(2), Progress = progress };

        // Act
        var result = await runner.RunAsync(EndlessEncode(), options, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(FfmpegErrors.TimedOut);
        lock (reports)
        {
            reports.Should().Contain(report => report.OutTimeMs > 0, "-progress pipe:1 reports while FFmpeg works");
        }
    }

    /// <summary>Verifies that a file FFmpeg cannot read ends in <c>ffmpeg.failed</c> with the exit code.</summary>
    [Fact]
    public async Task RunAsync_UnreadableFile_ReturnsFailedWithExitCode()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync();
        using var _ = limiter;
        var path = Path.Combine(_directory, "not-media.mkv");
        await File.WriteAllTextAsync(path, "this is not a Matroska file", TestContext.Current.CancellationToken);

        // Act
        var result = await runner.RunAsync(new FfprobeCommandBuilder(MediaInput.FromFile(path)).ShowFormat().Build(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(FfmpegErrors.FailedCode);
        result.Error.Extensions![FfmpegErrors.ExitCodeExtension].Should().Be(1);
    }

    /// <summary>Verifies that a server without FFmpeg answers <c>ffmpeg.unavailable</c> and starts nothing.</summary>
    [Fact]
    public async Task RunAsync_NoFfmpeg_ReturnsUnavailable()
    {
        // Arrange
        var options = Options.Create(new FfmpegRunnerOptions());
        using var limiter = new FfmpegLimiter(options);
        var provider = new FixedFfmpegProvider(new FfmpegDiscovery(FfmpegStatus.NotFound, "FFmpeg was not found.", null));
        var runner = new FfmpegRunner(provider, limiter, options, NullLogger<FfmpegRunner>.Instance);

        // Act
        var result = await runner.RunAsync(new FfprobeCommandBuilder(MediaInput.FromFile(Path.Combine(_directory, "a.mkv"))).ShowFormat().Build(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(FfmpegErrors.Unavailable);
    }

    /// <summary>Verifies that a run that cannot get a slot in time answers <c>ffmpeg.busy</c>, while the running one is unaffected.</summary>
    [Fact]
    public async Task RunAsync_PoolFull_ReturnsBusyAfterSlotWait()
    {
        // Arrange
        var (runner, limiter) = await RealFfmpeg.CreateRunnerAsync(maxParallelTranscodes: 1);
        using var _ = limiter;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var first = runner.RunAsync(EndlessEncode(), cancellationToken: cancel.Token);

        // Act
        var second = await runner.RunAsync(EndlessEncode(), new FfmpegRunOptions { SlotWait = TimeSpan.FromMilliseconds(300) }, TestContext.Current.CancellationToken);

        // Assert
        second.Error.Should().Be(FfmpegErrors.Busy);
        first.IsCompleted.Should().BeFalse();
        await cancel.CancelAsync();
        var act = () => first;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // One frame of a tiny generated picture, written as Matroska.
    private static FfmpegCommand TestClip(MediaOutput output) => new FfmpegCommandBuilder(FfmpegJobKind.Probe)
        .GeneratedInput(FilterGraph.Of(new Filter("color").With("size", "16x16").With("duration", 0.04)))
        .Output(output, options => options.VideoFrames(1).Format("matroska"))
        .Build();

    // An encode that never ends by itself: a test pattern without a duration, in real time, into the null muxer.
    private static FfmpegCommand EndlessEncode() => new FfmpegCommandBuilder()
        .WithProgress()
        .GeneratedInput(FilterGraph.Of(new Filter("testsrc").With("size", "64x64").With("rate", 25)))
        .Output(MediaOutput.Discard)
        .Build();

    // Progress<T> would post to the thread pool, after the run may have ended; the test wants the reports at once.
    private sealed class SynchronousProgress(List<FfmpegProgress> reports) : IProgress<FfmpegProgress>
    {
        public void Report(FfmpegProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
