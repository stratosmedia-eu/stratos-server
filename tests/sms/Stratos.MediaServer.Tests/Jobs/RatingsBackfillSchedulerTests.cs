// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Server;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Jobs;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Tests.Jobs;

/// <summary>Verifies the one-time initial rating backfill marker behavior.</summary>
public sealed class RatingsBackfillSchedulerTests
{
    private static readonly CancellationToken _cancel = TestContext.Current.CancellationToken;

    /// <summary>Verifies startup queues one low-priority backfill and writes its marker once migrations are complete.</summary>
    [Fact]
    public async Task TryScheduleAsync_MarkerMissing_QueuesLowPriorityJobAndStoresMarker()
    {
        var queue = Substitute.For<IBackgroundJobQueue>();
        var settings = Substitute.For<IServerSettingStore>();
        var migrations = ReadyMigrations();
        settings.GetAsync(RatingsBackfillScheduler.MarkerKey, _cancel).Returns((ServerSetting?)null);
        queue.EnqueueAsync(Arg.Any<BackgroundJobRequest>(), _cancel).Returns(Guid.CreateVersion7());
        var scheduler = new RatingsBackfillScheduler(queue, settings, TimeProvider.System, migrations, NullLogger<RatingsBackfillScheduler>.Instance);

        var scheduled = await scheduler.TryScheduleAsync(_cancel);

        scheduled.Should().BeTrue();
        await queue.Received(1).EnqueueAsync(
            new BackgroundJobRequest(RatingsBackfillJobHandler.JobKind, Priority: BackgroundJobPriority.Low), _cancel);
        await settings.Received(1).SetAsync(
            new ServerSetting(RatingsBackfillScheduler.MarkerKey, "1"), Arg.Any<DateTimeOffset>(), _cancel);
    }

    /// <summary>Verifies an existing marker prevents a duplicate startup enqueue.</summary>
    [Fact]
    public async Task TryScheduleAsync_MarkerSet_DoesNotQueueAgain()
    {
        var queue = Substitute.For<IBackgroundJobQueue>();
        var settings = Substitute.For<IServerSettingStore>();
        settings.GetAsync(RatingsBackfillScheduler.MarkerKey, _cancel)
            .Returns(new ServerSetting(RatingsBackfillScheduler.MarkerKey, "1"));
        var scheduler = new RatingsBackfillScheduler(queue, settings, TimeProvider.System, ReadyMigrations(), NullLogger<RatingsBackfillScheduler>.Instance);

        var scheduled = await scheduler.TryScheduleAsync(_cancel);

        scheduled.Should().BeTrue();
        queue.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>Verifies startup waits until migrations complete before reading the marker or enqueueing work.</summary>
    [Fact]
    public async Task TryScheduleAsync_MigrationsPending_DoesNotReadSettingsOrQueue()
    {
        var queue = Substitute.For<IBackgroundJobQueue>();
        var settings = Substitute.For<IServerSettingStore>();
        var scheduler = new RatingsBackfillScheduler(queue, settings, TimeProvider.System, new MigrationState(), NullLogger<RatingsBackfillScheduler>.Instance);

        var scheduled = await scheduler.TryScheduleAsync(_cancel);

        scheduled.Should().BeFalse();
        settings.ReceivedCalls().Should().BeEmpty();
        queue.ReceivedCalls().Should().BeEmpty();
    }

    private static MigrationState ReadyMigrations()
    {
        var migrations = new MigrationState();
        migrations.MarkCompleted();
        return migrations;
    }
}
