// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Jobs;

/// <summary>
/// Keeps the background jobs (TRK-01): the persistent queue. Only the runner of the host changes a job's state;
/// one server process runs the queue.
/// </summary>
public interface IBackgroundJobStore
{
    /// <summary>
    /// Stores a queued job, unless a job of the same kind and item is already queued or running: then that one stays and its
    /// identifier comes back.
    /// </summary>
    /// <param name="job">The job, in state <see cref="BackgroundJobState.Queued"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The identifier of the job that is now in the queue for that work.</returns>
    Task<Guid> EnqueueAsync(BackgroundJob job, CancellationToken cancellationToken = default);

    /// <summary>Gets a job.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The job, or <c>null</c>.</returns>
    Task<BackgroundJob?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts the jobs that were running when the server stopped without finishing them back into the queue (a crash, a kill).
    /// Their started attempt stays counted, so a job that keeps killing the server runs out of attempts.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many jobs went back.</returns>
    Task<int> RequeueInterruptedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the next job to run and marks it running with one more attempt: the highest priority, then the oldest, among the
    /// queued jobs whose time has come and whose kind may start now.
    /// </summary>
    /// <param name="anyPriorityKinds">Kinds whose jobs may start at any priority.</param>
    /// <param name="highPriorityKinds">Kinds whose jobs may start only at <see cref="BackgroundJobPriority.High"/> (analysis while it is paused).</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The job as it now is, or <c>null</c> when none may start.</returns>
    Task<BackgroundJob?> ClaimNextAsync(
        IReadOnlyCollection<string> anyPriorityKinds,
        IReadOnlyCollection<string> highPriorityKinds,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Marks a running job succeeded.</summary>
    /// <param name="id">The job.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task CompleteAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Records a failed attempt of a running job: back into the queue for another attempt, or failed for good.</summary>
    /// <param name="id">The job.</param>
    /// <param name="message">What went wrong (cut to <see cref="BackgroundJob.MaxErrorLength"/>).</param>
    /// <param name="retryAt">When to try again; <c>null</c> to fail for good.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task FailAsync(Guid id, string message, DateTimeOffset? retryAt, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Puts a running job back into the queue without counting its attempt: it was paused or the server stopped.</summary>
    /// <param name="id">The job.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task ReleaseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the queued jobs of some kinds, whatever their <see cref="BackgroundJob.NotBefore"/>: a job waiting for its retry
    /// still counts.
    /// </summary>
    /// <param name="kinds">The kinds to count.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many jobs of those kinds are queued.</returns>
    Task<int> CountQueuedAsync(IReadOnlyCollection<string> kinds, CancellationToken cancellationToken = default);

    /// <summary>Deletes the jobs that succeeded or failed before a moment.</summary>
    /// <param name="finishedBefore">The moment.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many were deleted.</returns>
    Task<int> DeleteFinishedAsync(DateTimeOffset finishedBefore, CancellationToken cancellationToken = default);

    /// <summary>Lists jobs for server admins: running first, then queued, then the rest, newest first within each.</summary>
    /// <param name="state">Only jobs in this state; every job when <c>null</c>.</param>
    /// <param name="page">The page. It must be valid (<see cref="PageRequest.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page and the total number of jobs that match.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="page"/> is out of range.</exception>
    Task<(IReadOnlyList<BackgroundJob> Jobs, int Total)> ListAsync(BackgroundJobState? state, PageRequest page, CancellationToken cancellationToken = default);
}
