// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IBackgroundJobStore"/> must have on every database provider (TRK-01): one pending job per kind and
/// item, claims by priority then age within the allowed kinds, the life of a job through its states, and what a restart
/// finds. Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class BackgroundJobStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that the same work is queued once, that a job without an item is never merged, and that finished work can be queued again.</summary>
    [Fact]
    public async Task EnqueueAsync_SameKindAndItem_ReturnsTheWaitingJob()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var kind = NewKind();

        // Act
        var first = await store.EnqueueAsync(NewJob(kind, item.Id), Cancel);
        var again = await store.EnqueueAsync(NewJob(kind, item.Id), Cancel);
        var withoutItemA = await store.EnqueueAsync(NewJob(kind, null), Cancel);
        var withoutItemB = await store.EnqueueAsync(NewJob(kind, null), Cancel);
        var claimed = await store.ClaimNextAsync([kind], [], _now, Cancel);
        var whileRunning = await store.EnqueueAsync(NewJob(kind, item.Id), Cancel);
        await store.CompleteAsync(first, _now, Cancel);
        var afterDone = await store.EnqueueAsync(NewJob(kind, item.Id), Cancel);

        // Assert
        again.Should().Be(first);
        withoutItemB.Should().NotBe(withoutItemA);
        claimed!.Id.Should().Be(first, "the oldest job of the same priority comes first");
        whileRunning.Should().Be(first);
        afterDone.Should().NotBe(first);
    }

    /// <summary>
    /// Verifies the claim: highest priority first, then the oldest; only allowed kinds; a high-only kind gives only its
    /// high-priority jobs; a job waiting for a retry stays; the claim counts an attempt and marks it running.
    /// </summary>
    [Fact]
    public async Task ClaimNextAsync_MixedQueue_PriorityAgeKindsAndTime()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var analysis = NewKind();
        var other = NewKind();
        var low = await store.EnqueueAsync(NewJob(analysis, null, BackgroundJobPriority.Low, _now.AddMinutes(-3)), Cancel);
        var normal = await store.EnqueueAsync(NewJob(analysis, null, BackgroundJobPriority.Normal, _now.AddMinutes(-2)), Cancel);
        var high = await store.EnqueueAsync(NewJob(analysis, null, BackgroundJobPriority.High, _now.AddMinutes(-1)), Cancel);
        var later = await store.EnqueueAsync(NewJob(other, null, BackgroundJobPriority.High, _now, notBefore: _now.AddMinutes(5)), Cancel);

        // Act
        var none = await store.ClaimNextAsync([other], [], _now, Cancel);
        var first = await store.ClaimNextAsync([], [analysis], _now, Cancel);
        var highOnlyAgain = await store.ClaimNextAsync([], [analysis], _now, Cancel);
        var second = await store.ClaimNextAsync([analysis], [], _now, Cancel);
        var third = await store.ClaimNextAsync([analysis, other], [], _now, Cancel);
        var due = await store.ClaimNextAsync([other], [], _now.AddMinutes(5), Cancel);

        // Assert
        none.Should().BeNull("the only job of that kind waits until later");
        first!.Id.Should().Be(high);
        first.State.Should().Be(BackgroundJobState.Running);
        first.Attempts.Should().Be(1);
        first.StartedAt.Should().Be(_now);
        highOnlyAgain.Should().BeNull("while analysis waits, only high-priority jobs start");
        second!.Id.Should().Be(normal);
        third!.Id.Should().Be(low);
        due!.Id.Should().Be(later);
    }

    /// <summary>
    /// Verifies a job's life: a failed attempt with a retry goes back to the queue with its error and time; a release puts it
    /// back without counting the attempt; a last failure ends it with a finish time; a success clears the error.
    /// </summary>
    [Fact]
    public async Task Lifecycle_QueuedJob_FailRetryReleaseCompleteAndFail()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var kind = NewKind();
        // Explicit creation times: two jobs created in the same millisecond are ordered by their v7 IDs, whose order within
        // one millisecond is random, so the first claim would sometimes take the other job.
        var id = await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddSeconds(-2)), Cancel);
        var failing = await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddSeconds(-1)), Cancel);

        // Act
        await store.ClaimNextAsync([kind], [], _now, Cancel);
        await store.FailAsync(id, new string('x', 3_000), _now.AddMinutes(1), _now, Cancel);
        var retrying = await store.GetByIdAsync(id, Cancel);
        await store.ClaimNextAsync([kind], [], _now, Cancel);
        await store.ReleaseAsync(failing, Cancel);
        var released = await store.GetByIdAsync(failing, Cancel);
        await store.ClaimNextAsync([kind], [], _now.AddMinutes(1), Cancel);
        await store.CompleteAsync(id, _now.AddMinutes(2), Cancel);
        var done = await store.GetByIdAsync(id, Cancel);
        await store.ClaimNextAsync([kind], [], _now.AddMinutes(2), Cancel);
        await store.FailAsync(failing, "Not a video.", null, _now.AddMinutes(3), Cancel);
        var failed = await store.GetByIdAsync(failing, Cancel);

        // Assert
        retrying!.State.Should().Be(BackgroundJobState.Queued);
        retrying.Error.Should().HaveLength(BackgroundJob.MaxErrorLength);
        retrying.NotBefore.Should().Be(_now.AddMinutes(1));
        retrying.Attempts.Should().Be(1);
        released!.State.Should().Be(BackgroundJobState.Queued);
        released.Attempts.Should().Be(0, "a paused attempt does not count");
        done!.State.Should().Be(BackgroundJobState.Succeeded);
        done.Attempts.Should().Be(2);
        done.Error.Should().BeNull();
        done.FinishedAt.Should().Be(_now.AddMinutes(2));
        failed!.State.Should().Be(BackgroundJobState.Failed);
        failed.Error.Should().Be("Not a video.");
        failed.FinishedAt.Should().Be(_now.AddMinutes(3));
    }

    /// <summary>
    /// Verifies what a restart finds: jobs left running go back to the queue with their attempt counted; finished jobs older
    /// than the limit are deleted; deleting an item deletes its jobs.
    /// </summary>
    [Fact]
    public async Task Restart_InterruptedJobs_RequeuesAndDeletesOldFinished()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var kind = NewKind();
        var interrupted = await store.EnqueueAsync(NewJob(kind, null), Cancel);
        var old = await store.EnqueueAsync(NewJob(NewKind(), null), Cancel);
        var ofItem = await store.EnqueueAsync(NewJob(NewKind(), item.Id), Cancel);
        await store.ClaimNextAsync([kind], [], _now, Cancel);
        var oldJob = await store.GetByIdAsync(old, Cancel);
        await store.ClaimNextAsync([oldJob!.Kind], [], _now, Cancel);
        await store.CompleteAsync(old, _now.AddDays(-8), Cancel);

        // Act
        var requeued = await store.RequeueInterruptedAsync(Cancel);
        var deleted = await store.DeleteFinishedAsync(_now.AddDays(-7), Cancel);
        await using (var connection = await OpenConnectionAsync())
        {
            await connection.ExecuteAsync("DELETE FROM media_items WHERE id = @Id", new { item.Id });
        }

        // Assert
        requeued.Should().BeGreaterThanOrEqualTo(1);
        var resumed = await store.GetByIdAsync(interrupted, Cancel);
        resumed!.State.Should().Be(BackgroundJobState.Queued);
        resumed.Attempts.Should().Be(1, "an attempt a crash interrupted stays counted");
        deleted.Should().BeGreaterThanOrEqualTo(1);
        (await store.GetByIdAsync(old, Cancel)).Should().BeNull();
        (await store.GetByIdAsync(ofItem, Cancel)).Should().BeNull("deleting an item deletes its jobs");
    }

    /// <summary>Verifies the list for admins: running first, then queued, newest first; the state filter; the total.</summary>
    [Fact]
    public async Task ListAsync_MixedStates_OrderFilterAndTotal()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var kind = NewKind();
        var older = await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddMinutes(-2)), Cancel);
        var newer = await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddMinutes(-1)), Cancel);
        var running = await store.EnqueueAsync(NewJob(kind, null, BackgroundJobPriority.High, _now.AddMinutes(-3)), Cancel);
        await store.ClaimNextAsync([kind], [], _now, Cancel);

        // Act
        var all = await store.ListAsync(null, new PageRequest(1, 100), Cancel);
        var queued = await store.ListAsync(BackgroundJobState.Queued, new PageRequest(1, 100), Cancel);

        // Assert
        var mine = all.Jobs.Where(job => job.Kind == kind).Select(job => job.Id).ToArray();
        mine.Should().Equal(running, newer, older);
        all.Total.Should().BeGreaterThanOrEqualTo(3);
        queued.Jobs.Should().OnlyContain(job => job.State == BackgroundJobState.Queued);
        queued.Jobs.Where(job => job.Kind == kind).Select(job => job.Id).Should().Equal(newer, older);
        queued.Total.Should().Be(queued.Jobs.Count);
    }

    // Every test uses kinds of its own: the tests of this class share one database.
    /// <summary>Verifies M1's count: only queued jobs of the asked kinds count, and a job waiting for its retry (a future not-before time) still counts.</summary>
    [Fact]
    public async Task CountQueuedAsync_QueuedRetryingRunningAndOtherKinds_CountsOnlyQueuedOfTheKinds()
    {
        // Arrange
        var store = await GetAsync<IBackgroundJobStore>();
        var kind = NewKind();
        var other = NewKind();
        var running = await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddMinutes(-3)), Cancel);
        await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddMinutes(-2)), Cancel);
        await store.EnqueueAsync(NewJob(kind, null, createdAt: _now.AddMinutes(-1), notBefore: _now.AddHours(1)), Cancel);
        await store.EnqueueAsync(NewJob(other, null), Cancel);

        // Act
        var claimed = await store.ClaimNextAsync([kind], [], _now, Cancel);
        var countKind = await store.CountQueuedAsync([kind], Cancel);
        var countBoth = await store.CountQueuedAsync([kind, other], Cancel);
        var countNone = await store.CountQueuedAsync([], Cancel);

        // Assert
        claimed!.Id.Should().Be(running);
        countKind.Should().Be(2, "the running job does not count, the job waiting for a retry does");
        countBoth.Should().Be(3);
        countNone.Should().Be(0);
    }

    private static string NewKind() => $"test.k{Guid.NewGuid():N}"[..20];

    private static BackgroundJob NewJob(
        string kind,
        Guid? itemId,
        BackgroundJobPriority priority = BackgroundJobPriority.Normal,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? notBefore = null) =>
        new(Guid.CreateVersion7(), kind, itemId, priority, BackgroundJobState.Queued, "{\"x\":1}", 0, 3, null, createdAt ?? _now, notBefore ?? createdAt ?? _now);
}
