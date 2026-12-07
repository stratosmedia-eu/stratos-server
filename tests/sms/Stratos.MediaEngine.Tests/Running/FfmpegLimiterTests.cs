// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the concurrency limit: its two pools, waiting, giving up, and canceling.</summary>
public sealed class FfmpegLimiterTests : IDisposable
{
    private readonly FfmpegLimiter _limiter = new(Options.Create(new FfmpegRunnerOptions { MaxParallelProbes = 2, MaxParallelTranscodes = 1 }));

    /// <inheritdoc/>
    public void Dispose() => _limiter.Dispose();

    /// <summary>Verifies that the pool lets its limit in, makes the next one wait, and lets it in when a slot is freed.</summary>
    [Fact]
    public async Task AcquireAsync_PoolFull_WaitsForAFreeSlot()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var first = await _limiter.AcquireAsync(FfmpegJobKind.Probe, null, ct);
        using var second = await _limiter.AcquireAsync(FfmpegJobKind.Probe, null, ct);

        // Act
        var third = _limiter.AcquireAsync(FfmpegJobKind.Probe, null, ct);
        await Task.Delay(100, ct);
        var waitedWhileFull = !third.IsCompleted;
        first!.Dispose();
        using var slot = await third.WaitAsync(TimeSpan.FromSeconds(5), ct);

        // Assert
        waitedWhileFull.Should().BeTrue();
        slot.Should().NotBeNull();
        _limiter.Running(FfmpegJobKind.Probe).Should().Be(2);
    }

    /// <summary>Verifies that probes and transcodes have separate pools: a full transcode pool does not hold up a probe.</summary>
    [Fact]
    public async Task AcquireAsync_TranscodePoolFull_ProbeStillRuns()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var transcode = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, null, ct);

        // Act
        using var probe = await _limiter.AcquireAsync(FfmpegJobKind.Probe, TimeSpan.Zero, ct);
        using var secondTranscode = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, TimeSpan.Zero, ct);

        // Assert
        probe.Should().NotBeNull();
        secondTranscode.Should().BeNull();
        _limiter.Running(FfmpegJobKind.Transcode).Should().Be(1);
    }

    /// <summary>Verifies that a bounded wait gives up with <c>null</c> when no slot is freed in time.</summary>
    [Fact]
    public async Task AcquireAsync_WaitRunsOut_ReturnsNull()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var transcode = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, null, ct);

        // Act
        var slot = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, TimeSpan.FromMilliseconds(50), ct);

        // Assert
        slot.Should().BeNull();
    }

    /// <summary>Verifies that canceling a waiting caller throws and takes no slot.</summary>
    [Fact]
    public async Task AcquireAsync_CanceledWhileWaiting_ThrowsAndTakesNoSlot()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var transcode = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, null, ct);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        // Act
        var act = () => _limiter.AcquireAsync(FfmpegJobKind.Transcode, null, cancel.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        _limiter.Running(FfmpegJobKind.Transcode).Should().Be(1);
    }

    /// <summary>Verifies that disposing a slot twice frees it only once.</summary>
    [Fact]
    public async Task Dispose_Twice_ReleasesOnce()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var slot = await _limiter.AcquireAsync(FfmpegJobKind.Transcode, null, ct);

        // Act
        slot!.Dispose();
        slot.Dispose();

        // Assert
        _limiter.Running(FfmpegJobKind.Transcode).Should().Be(0);
        _limiter.TranscodeLimit.Should().Be(1);
    }

    /// <summary>Verifies that limits below 1 count as 1, so a typo cannot block every run.</summary>
    [Fact]
    public void Constructor_ZeroLimits_UsesOne()
    {
        // Act
        using var limiter = new FfmpegLimiter(Options.Create(new FfmpegRunnerOptions { MaxParallelProbes = 0, MaxParallelTranscodes = -3 }));

        // Assert
        limiter.ProbeLimit.Should().Be(1);
        limiter.TranscodeLimit.Should().Be(1);
    }
}
