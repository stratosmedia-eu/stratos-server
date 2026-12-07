// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Jobs.Backfill;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Tests.Jobs;

/// <summary>Verifies <see cref="AnalysisBackfill"/> (GAPS #58): batches, skipping, the queue limit, the admin request, and the scheduled pass.</summary>
public sealed class AnalysisBackfillTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 18, 3, 0, 0, TimeSpan.Zero);

    private readonly IAnalysisBackfillStore _store = Substitute.For<IAnalysisBackfillStore>();
    private readonly IBackgroundJobQueue _queue = Substitute.For<IBackgroundJobQueue>();
    private readonly IAnalysisBackfillSource _source = Substitute.For<IAnalysisBackfillSource>();
    private readonly Guid[] _ids = [.. Enumerable.Range(0, 120).Select(_ => Guid.CreateVersion7()).Order()];

    /// <summary>Sets up a trickplay-like source over 120 items.</summary>
    public AnalysisBackfillTests()
    {
        _source.Name.Returns("trickplay");
        _source.JobKind.Returns("trickplay.generate");
        _source.ItemKinds.Returns([ItemKind.Movie]);
        _source.IsAvailable().Returns(true);
        _store.CountOpenJobsAsync("trickplay.generate", Arg.Any<CancellationToken>()).Returns(0);
        _store.ListItemIdsAsync(Arg.Any<Guid?>(), Arg.Any<IReadOnlyCollection<ItemKind>>(), Arg.Any<Guid?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Guid>>([.. _ids.Where(id => call.ArgAt<Guid?>(2) is not { } after || id.CompareTo(after) > 0).Take(call.ArgAt<int>(3))]));
        _queue.EnqueueAsync(Arg.Any<BackgroundJobRequest>(), Arg.Any<CancellationToken>()).Returns(Guid.CreateVersion7());
    }

    /// <summary>Verifies that an admin pass queues at most one batch per step, skips items that have a result, and ends after the last item.</summary>
    [Fact]
    public async Task StepAsync_AdminRequest_QueuesBatchesAndSkipsExisting()
    {
        // Arrange
        _source.HasResultAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Guid>() == _ids[0]);
        var backfill = Create(scheduled: false, batch: 50);
        var library = Guid.CreateVersion7();

        // Act
        var requested = backfill.Request(library, []);
        var first = await backfill.StepAsync(analysisPaused: true, TestContext.Current.CancellationToken);
        var second = await backfill.StepAsync(analysisPaused: true, TestContext.Current.CancellationToken);
        var third = await backfill.StepAsync(analysisPaused: true, TestContext.Current.CancellationToken);
        var fourth = await backfill.StepAsync(analysisPaused: true, TestContext.Current.CancellationToken);

        // Assert
        requested.Value.Should().Equal("trickplay");
        (first, second, third, fourth).Should().Be((50, 50, 19, 0));
        await _queue.DidNotReceive().EnqueueAsync(Arg.Is<BackgroundJobRequest>(request => request.ItemId == _ids[0]), Arg.Any<CancellationToken>());
        await _queue.Received(119).EnqueueAsync(Arg.Is<BackgroundJobRequest>(request => request.Priority == BackgroundJobPriority.Low), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that nothing is queued while many jobs of the kind already wait.</summary>
    [Fact]
    public async Task StepAsync_QueueFull_QueuesNothing()
    {
        // Arrange
        _source.HasResultAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        _store.CountOpenJobsAsync("trickplay.generate", Arg.Any<CancellationToken>()).Returns(100);
        var backfill = Create(scheduled: false, batch: 50);
        backfill.Request(Guid.CreateVersion7(), ["trickplay"]);

        // Act
        var queued = await backfill.StepAsync(analysisPaused: false, TestContext.Current.CancellationToken);

        // Assert
        queued.Should().Be(0);
    }

    /// <summary>Verifies the refusals: an unknown name is a validation error and an analysis that cannot run is a conflict.</summary>
    [Fact]
    public void Request_UnknownOrUnavailable_Fails()
    {
        // Arrange
        var backfill = Create(scheduled: false, batch: 50);
        _source.IsAvailable().Returns(false);

        // Act
        var unknown = backfill.Request(Guid.CreateVersion7(), ["nope"]);
        var unavailable = backfill.Request(Guid.CreateVersion7(), ["trickplay"]);
        var all = backfill.Request(Guid.CreateVersion7(), []);

        // Assert
        unknown.Error.Code.Should().Be("analysis.kindUnknown");
        unavailable.Error.Code.Should().Be("analysis.unavailable");
        all.Value.Should().BeEmpty("nothing is available, so nothing runs");
    }

    /// <summary>Verifies that the scheduled pass waits while analysis is paused and then walks every library.</summary>
    [Fact]
    public async Task StepAsync_ScheduledPass_WaitsForQuietAndRuns()
    {
        // Arrange
        _source.HasResultAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        var backfill = Create(scheduled: true, batch: 10);

        // Act
        var paused = await backfill.StepAsync(analysisPaused: true, TestContext.Current.CancellationToken);
        var running = await backfill.StepAsync(analysisPaused: false, TestContext.Current.CancellationToken);

        // Assert
        paused.Should().Be(0);
        running.Should().Be(10);
        await _store.Received().ListItemIdsAsync(Arg.Is<Guid?>(library => library == null), Arg.Any<IReadOnlyCollection<ItemKind>>(), Arg.Any<Guid?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    private AnalysisBackfill Create(bool scheduled, int batch) =>
        new([_source], _store, _queue, new AnalysisBackfillOptions { ScheduledEnabled = scheduled, BatchSize = batch }, new FixedTimeProvider(_now));
}
