// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using NSubstitute;
using Stratos.Core.Playback;

namespace Stratos.Core.Tests.Playback;

/// <summary>Tests how progress reports become plays and watch time for the admin Dashboard (SSM-10.2).</summary>
public sealed class PlayActivityRecorderTests
{
    private static readonly DateTimeOffset _start = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);

    private readonly Guid _profile = Guid.CreateVersion7();
    private readonly Guid _item = Guid.CreateVersion7();
    private readonly IPlayActivityStore _store = Substitute.For<IPlayActivityStore>();
    private readonly FixedTimeProvider _time = new(_start);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a database error while storing never reaches the caller and is counted (SECREVIEW L6).</summary>
    [Fact]
    public async Task RecordAsync_StoreFails_DoesNotThrowAndCounts()
    {
        // Arrange
        _store.AddAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<long>(), Cancel).Returns(Task.FromException(new TestDbException()));
        var recorder = new PlayActivityRecorder(_store, _time);

        // Act
        await recorder.RecordAsync(_profile, _item, 5_000, isPaused: false, Cancel);

        // Assert
        recorder.FailedWrites.Should().Be(1);
    }

    /// <summary>Verifies that the recorder no longer prunes by itself: that is the daily service's job (SECREVIEW L6).</summary>
    [Fact]
    public async Task RecordAsync_AnyReport_NeverPrunes()
    {
        var recorder = new PlayActivityRecorder(_store, _time);

        await recorder.RecordAsync(_profile, _item, 5_000, isPaused: false, Cancel);

        await _store.DidNotReceive().PruneAsync(Arg.Any<DateOnly>(), Cancel);
    }

    /// <summary>Verifies that the first report of a play counts one play and no watch time yet.</summary>
    [Fact]
    public async Task RecordAsync_FirstReport_CountsOnePlay()
    {
        // Arrange
        var recorder = new PlayActivityRecorder(_store, _time);

        // Act
        await recorder.RecordAsync(_profile, _item, 5_000, isPaused: false, Cancel);

        // Assert
        await _store.Received(1).AddAsync(_profile, _item, new DateOnly(2026, 11, 5), 1, 0, Cancel);
    }

    /// <summary>Verifies that reports after the first add up and are stored once ten seconds are pending, never more than the real time that passed.</summary>
    [Fact]
    public async Task RecordAsync_ContinuedPlay_StoresWatchTimeInChunks()
    {
        // Arrange
        var recorder = new PlayActivityRecorder(_store, _time);
        await recorder.RecordAsync(_profile, _item, 0, false, Cancel);
        _store.ClearReceivedCalls();

        // Act
        _time.UtcNow = _start.AddSeconds(5);
        await recorder.RecordAsync(_profile, _item, 5_000, false, Cancel);
        var afterFive = _store.ReceivedCalls().Count();
        _time.UtcNow = _start.AddSeconds(10);
        await recorder.RecordAsync(_profile, _item, 10_000, false, Cancel);

        // Assert
        afterFive.Should().Be(0);
        await _store.Received(1).AddAsync(_profile, _item, new DateOnly(2026, 11, 5), 0, 10_000, Cancel);
    }

    /// <summary>Verifies that a seek forward does not count the skipped time as watched.</summary>
    [Fact]
    public async Task RecordAsync_SeekForward_CountsOnlyElapsedTime()
    {
        // Arrange
        var recorder = new PlayActivityRecorder(_store, _time);
        await recorder.RecordAsync(_profile, _item, 0, false, Cancel);
        _store.ClearReceivedCalls();

        // Act
        _time.UtcNow = _start.AddSeconds(12);
        await recorder.RecordAsync(_profile, _item, 3_600_000, isPaused: true, Cancel);

        // Assert
        await _store.Received(1).AddAsync(_profile, _item, new DateOnly(2026, 11, 5), 0, 12_000, Cancel);
    }

    /// <summary>Verifies that a report after a long gap is a new play.</summary>
    [Fact]
    public async Task RecordAsync_AfterLongGap_CountsANewPlay()
    {
        // Arrange
        var recorder = new PlayActivityRecorder(_store, _time);
        await recorder.RecordAsync(_profile, _item, 0, false, Cancel);
        _store.ClearReceivedCalls();

        // Act
        _time.UtcNow = _start.Add(PlayActivityRecorder.PlayGap).AddMinutes(1);
        await recorder.RecordAsync(_profile, _item, 0, false, Cancel);

        // Assert
        await _store.Received(1).AddAsync(_profile, _item, new DateOnly(2026, 11, 5), 1, 0, Cancel);
    }

    private sealed class TestDbException : DbException
    {
    }
}
