// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Access;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Playback;
using Stratos.Sdk;
using Stratos.Sdk.Progress;

namespace Stratos.Core.Tests.Playback;

/// <summary>The played thresholds, the resume rules, and the write coalescing of progress reports (PROG-01).</summary>
public sealed class ReportProgressHandlerTests
{
    private const long Minute = 60_000;
    private const long Duration = 100 * Minute;

    private static readonly DateTimeOffset _start = new(2026, 10, 17, 20, 0, 0, TimeSpan.Zero);

    private readonly Guid _profile = Guid.CreateVersion7();
    private readonly MediaItem _item;
    private readonly IContentAccessPolicy _access = Substitute.For<IContentAccessPolicy>();
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly IPlaybackStateRepository _states = Substitute.For<IPlaybackStateRepository>();
    private readonly IEventPublisher _events = Substitute.For<IEventPublisher>();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly ProgressOptions _options = new();

    /// <summary>Creates a playable film of 100 minutes that the profile may see and has no state for.</summary>
    public ReportProgressHandlerTests()
    {
        _item = MediaItem.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.Movie, "Dune", _start, rootId: Guid.CreateVersion7(), path: "Dune/Dune.mkv", durationMs: Duration).Value;
        _access.CanSeeItemAsync(_profile, _item.Id, Arg.Any<CancellationToken>()).Returns(true);
        _items.GetByIdAsync(_item.Id, Arg.Any<CancellationToken>()).Returns(_item);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the thresholds: below 2 minutes nothing to resume, in between the position, from 90 % the item is played at position 0.</summary>
    /// <param name="positionMs">The reported position.</param>
    /// <param name="expectedPosition">The stored position.</param>
    /// <param name="expectedPlayed">Whether the item is stored as played.</param>
    [Theory]
    [InlineData(0L, 0L, false)]
    [InlineData(119_999L, 0L, false)]
    [InlineData(120_000L, 120_000L, false)]
    [InlineData(50 * Minute, 50 * Minute, false)]
    [InlineData(90 * Minute - 1, 90 * Minute - 1, false)]
    [InlineData(90 * Minute, 0L, true)]
    [InlineData(Duration, 0L, true)]
    public async Task HandleAsync_Position_AppliesTheThresholds(long positionMs, long expectedPosition, bool expectedPlayed)
    {
        // Arrange
        var handler = NewHandler();

        // Act
        var result = await handler.HandleAsync(_profile, new ProgressReport(_item.Id, positionMs), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        if (expectedPlayed)
        {
            await _states.Received(1).CompleteAsync(_profile, _item.Id, _start, Cancel);
            await _states.DidNotReceive().SaveAsync(Arg.Any<PlaybackState>(), Arg.Any<CancellationToken>());
        }
        else
        {
            await _states.Received(1).SaveAsync(
                Arg.Is<PlaybackState>(state => state.PositionMs == expectedPosition && !state.IsPlayed && state.LastPlayedAt == _start),
                Arg.Any<CancellationToken>());
            await _states.DidNotReceive().CompleteAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        }
    }

    /// <summary>Verifies that watching a played item again makes it in progress, and a short look at it keeps it played.</summary>
    [Fact]
    public async Task HandleAsync_PlayedItemWatchedAgain_IsInProgressOnlyPastTheResumeMinimum()
    {
        // Arrange
        var played = PlaybackState.Create(_profile, _item.Id, 0, isPlayed: true, _start.AddDays(-1)).Value;
        _states.GetAsync(_profile, _item.Id, Arg.Any<CancellationToken>()).Returns(played);
        var handler = NewHandler();

        // Act
        await handler.HandleAsync(_profile, new ProgressReport(_item.Id, 30_000), Cancel);
        _time.UtcNow = _start.AddMinutes(1);
        await handler.HandleAsync(_profile, new ProgressReport(_item.Id, 40 * Minute, IsPaused: true), Cancel);

        // Assert
        await _states.Received(1).SaveAsync(Arg.Is<PlaybackState>(state => state.IsPlayed && state.PositionMs == 0), Arg.Any<CancellationToken>());
        await _states.Received(1).SaveAsync(Arg.Is<PlaybackState>(state => !state.IsPlayed && state.PositionMs == 40 * Minute), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies the coalescing: one write per interval, but a pause and the played mark are always written.</summary>
    [Fact]
    public async Task HandleAsync_ManyReports_WritesOncePerIntervalExceptPauseAndPlayed()
    {
        // Arrange
        var handler = NewHandler();

        // Act
        for (var second = 0; second < 25; second += 5)
        {
            _time.UtcNow = _start.AddSeconds(second);
            await handler.HandleAsync(_profile, new ProgressReport(_item.Id, 10 * Minute + second * 1000), Cancel);
        }

        _time.UtcNow = _start.AddSeconds(26);
        await handler.HandleAsync(_profile, new ProgressReport(_item.Id, 10 * Minute + 26_000, IsPaused: true), Cancel);
        _time.UtcNow = _start.AddSeconds(27);
        await handler.HandleAsync(_profile, new ProgressReport(_item.Id, 95 * Minute), Cancel);

        // Assert: seconds 0, 10, 20 (every 10th), then pause at 26, then played at 27.
        await _states.Received(4).SaveAsync(Arg.Any<PlaybackState>(), Arg.Any<CancellationToken>());
        await _states.Received(1).CompleteAsync(_profile, _item.Id, _start.AddSeconds(27), Cancel);
        await _events.Received(7).PublishAsync(Arg.Any<ProgressReported>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that two profiles and two items have their own interval.</summary>
    [Fact]
    public void TryWrite_OtherProfileOrItem_IsNotHeldBack()
    {
        // Arrange
        var gate = new ProgressWriteGate(_options, _time);
        var other = Guid.CreateVersion7();

        // Act + Assert
        gate.TryWrite(_profile, _item.Id, mustWrite: false).Should().BeTrue();
        gate.TryWrite(_profile, _item.Id, mustWrite: false).Should().BeFalse();
        gate.TryWrite(other, _item.Id, mustWrite: false).Should().BeTrue();
        gate.TryWrite(_profile, other, mustWrite: false).Should().BeTrue();
        _time.UtcNow = _start.AddSeconds(11);
        gate.TryWrite(_profile, _item.Id, mustWrite: false).Should().BeTrue();
    }

    /// <summary>Verifies that an item the profile may not see, a series without a file, and a negative position change nothing.</summary>
    [Fact]
    public async Task HandleAsync_HiddenOrFilelessItemOrBadPosition_IsRefused()
    {
        // Arrange
        var hidden = Guid.CreateVersion7();
        _access.CanSeeItemAsync(_profile, hidden, Arg.Any<CancellationToken>()).Returns(false);
        var series = MediaItem.Create(Guid.CreateVersion7(), _item.LibraryId, ItemKind.Series, "Severance", _start).Value;
        _access.CanSeeItemAsync(_profile, series.Id, Arg.Any<CancellationToken>()).Returns(true);
        _items.GetByIdAsync(series.Id, Arg.Any<CancellationToken>()).Returns(series);
        var handler = NewHandler();

        // Act
        var notVisible = await handler.HandleAsync(_profile, new ProgressReport(hidden, 5 * Minute), Cancel);
        var noFile = await handler.HandleAsync(_profile, new ProgressReport(series.Id, 5 * Minute), Cancel);
        var negative = await handler.HandleAsync(_profile, new ProgressReport(_item.Id, -1), Cancel);

        // Assert
        notVisible.Error.Kind.Should().Be(Stratos.Core.Results.ErrorKind.NotFound);
        noFile.Error.Kind.Should().Be(Stratos.Core.Results.ErrorKind.NotFound);
        negative.Error.Should().Be(PlaybackStateErrors.PositionInvalid);
        await _states.DidNotReceive().SaveAsync(Arg.Any<PlaybackState>(), Arg.Any<CancellationToken>());
        await _events.DidNotReceive().PublishAsync(Arg.Any<ProgressReported>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies the manual marks: played forgets the position, unplayed clears the mark, and both are refused for a hidden item.</summary>
    [Fact]
    public async Task SetPlayed_MarkPlayedThenUnplayed_StoresBothStates()
    {
        // Arrange
        var current = PlaybackState.Create(_profile, _item.Id, 30 * Minute, isPlayed: false, _start.AddHours(-1)).Value;
        _states.GetAsync(_profile, _item.Id, Arg.Any<CancellationToken>()).Returns(current);
        var handler = new SetPlayedHandler(_access, _items, _states, new ProgressWriteGate(_options, _time), _time);
        var hidden = Guid.CreateVersion7();

        // Act
        var played = await handler.MarkPlayedAsync(_profile, _item.Id, Cancel);
        var unplayed = await handler.MarkUnplayedAsync(_profile, _item.Id, Cancel);
        var refused = await handler.MarkPlayedAsync(_profile, hidden, Cancel);

        // Assert
        played.IsSuccess.Should().BeTrue();
        unplayed.IsSuccess.Should().BeTrue();
        refused.IsFailure.Should().BeTrue();
        await _states.Received(1).SaveAsync(Arg.Is<PlaybackState>(state => state.IsPlayed && state.PositionMs == 0 && state.LastPlayedAt == _start), Arg.Any<CancellationToken>());
        await _states.Received(1).SaveAsync(Arg.Is<PlaybackState>(state => !state.IsPlayed && state.PositionMs == 0 && state.LastPlayedAt == null), Arg.Any<CancellationToken>());
        await _states.DidNotReceive().CompleteAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that explicitly marking played clears the position and resets the write gate.</summary>
    [Fact]
    public async Task SetPlayed_UpdatePlayedTrue_ClearsPositionAndResetsWriteGate()
    {
        // Arrange
        var current = PlaybackState.Create(_profile, _item.Id, 180_000, lastPlayedAt: _start.AddHours(-1)).Value;
        _states.GetAsync(_profile, _item.Id, Arg.Any<CancellationToken>()).Returns(current);
        var gate = new ProgressWriteGate(_options, _time);
        var handler = new SetPlayedHandler(_access, _items, _states, gate, _time);

        // Act
        var outcome = await handler.UpdateAsync(_profile, _item.Id, positionMs: 180_000, isPlayed: true, lastPlayedAt: null, Cancel);

        // Assert
        outcome.IsSuccess.Should().BeTrue();
        await _states.Received(1).UpdateAsync(_profile, _item.Id, 0, true, _start, Cancel);
        gate.TryWrite(_profile, _item.Id, mustWrite: false).Should().BeFalse();
    }

    private ReportProgressHandler NewHandler() =>
        new(_access, _items, _states, new ProgressWriteGate(_options, _time), new PlayActivityRecorder(Substitute.For<IPlayActivityStore>(), _time), _events, _options, _time, Substitute.For<Stratos.Core.Items.Queries.IItemBrowseQueries>());
}
