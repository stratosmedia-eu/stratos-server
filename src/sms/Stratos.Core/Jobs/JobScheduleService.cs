// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Stratos.Core.Results;

namespace Stratos.Core.Jobs;

/// <summary>
/// Manages the persisted background analysis schedule (TRK-05): migrates legacy <see cref="BackgroundJobOptions"/>
/// quiet hours on first read, caches the active schedule in memory, validates updates and overrides, and wakes the
/// <see cref="BackgroundJobSignal"/> whenever the schedule or an override changes.
/// </summary>
/// <param name="store">Persists the schedule row.</param>
/// <param name="options">Legacy queue options, consulted once when no schedule row exists yet.</param>
/// <param name="signal">Wakes the background job runner immediately on changes.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">Writes a stored schedule that cannot be read.</param>
public sealed partial class JobScheduleService(
    IJobScheduleStore store,
    BackgroundJobOptions options,
    BackgroundJobSignal signal,
    TimeProvider time,
    ILogger<JobScheduleService> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JobSchedule? _cached;

    /// <summary>Gets the current schedule, initializing and persisting it from legacy options or defaults if absent.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The active schedule.</returns>
    public async Task<JobSchedule> GetAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _cached) is { } cached)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cached is not null)
            {
                return _cached;
            }

            return await LoadUnlockedAsync(time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Replaces the schedule windows, concurrency limit, and FFmpeg priority setting.</summary>
    /// <param name="windows">The new allowed local-time windows.</param>
    /// <param name="maxConcurrentAnalysisJobs">How many background analysis jobs may run concurrently.</param>
    /// <param name="lowPriorityFfmpeg">Whether background analysis runs FFmpeg at lower OS priority.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The saved, normalized schedule, or a validation error.</returns>
    public async Task<Result<JobSchedule>> UpdateAsync(
        IReadOnlyList<JobScheduleWindow> windows,
        int maxConcurrentAnalysisJobs,
        bool lowPriorityFfmpeg,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(windows);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            var current = await LoadUnlockedAsync(now, cancellationToken).ConfigureAwait(false);
            var activeOverride = current.Override.IsActive(now) ? current.Override : JobScheduleOverride.None;

            var created = JobSchedule.Create(windows, maxConcurrentAnalysisJobs, lowPriorityFfmpeg, activeOverride, now);
            if (created.IsFailure)
            {
                return created;
            }

            await store.SaveAsync(created.Value, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _cached, created.Value);
            signal.Set();
            return created;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Activates a "run now" override until <paramref name="until"/> (or until the analysis queue empties when <c>null</c>).</summary>
    /// <param name="until">The UTC deadline, or <c>null</c> to run until the queue is empty.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The updated schedule, or a validation error when <paramref name="until"/> is not in the future.</returns>
    public async Task<Result<JobSchedule>> RunNowAsync(DateTimeOffset? until, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            if (until is { } deadline && deadline <= now)
            {
                return Result.Failure<JobSchedule>(Error.Validation("jobs.schedule.untilInPast", "The 'until' time must be in the future."));
            }

            var current = await LoadUnlockedAsync(now, cancellationToken).ConfigureAwait(false);
            var updated = current.WithOverride(JobScheduleOverride.RunNow(until?.ToUniversalTime()), now);
            await store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _cached, updated);
            signal.Set();
            return Result.Success(updated);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Activates a "pause all" override until <paramref name="until"/>.</summary>
    /// <param name="until">The UTC deadline; must be in the future.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The updated schedule, or a validation error when <paramref name="until"/> is not in the future.</returns>
    public async Task<Result<JobSchedule>> PauseUntilAsync(DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            if (until <= now)
            {
                return Result.Failure<JobSchedule>(Error.Validation("jobs.schedule.untilInPast", "The 'until' time must be in the future."));
            }

            var current = await LoadUnlockedAsync(now, cancellationToken).ConfigureAwait(false);
            var updated = current.WithOverride(JobScheduleOverride.PauseUntil(until.ToUniversalTime()), now);
            await store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _cached, updated);
            signal.Set();
            return Result.Success(updated);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Clears a temporary override, but only the one the caller decided on (for example, an indefinite "run now" that drained the
    /// analysis queue). When the schedule changed meanwhile (a newer pause or run-now, or an edit), nothing is cleared.
    /// </summary>
    /// <param name="decidedOn">The schedule whose override the caller evaluated.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the override was cleared; <c>false</c> when the stored schedule no longer matches <paramref name="decidedOn"/>.</returns>
    public async Task<bool> ClearOverrideAsync(JobSchedule decidedOn, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decidedOn);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            var current = await LoadUnlockedAsync(now, cancellationToken).ConfigureAwait(false);
            if (current.Override.Kind == JobScheduleOverrideKind.None
                || current.Override != decidedOn.Override
                || current.UpdatedAt != decidedOn.UpdatedAt)
            {
                return false;
            }

            var updated = current.WithOverride(JobScheduleOverride.None, now);
            await store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _cached, updated);
            signal.Set();
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _gate.Dispose();

    private async Task<JobSchedule> LoadUnlockedAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var stored = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        JobSchedule loaded;
        if (stored.IsSuccess)
        {
            loaded = stored.Value;
        }
        else
        {
            // No row yet is the first start. A damaged row must not stop the job runner: log it and start over the same way.
            if (stored.Error.Kind != ErrorKind.NotFound)
            {
                LogStoredScheduleUnreadable(logger, stored.Error.Code);
            }

            loaded = await CreateInitialAsync(now, cancellationToken).ConfigureAwait(false);
            await store.SaveAsync(loaded, cancellationToken).ConfigureAwait(false);
        }

        Volatile.Write(ref _cached, loaded);
        return loaded;
    }

    private async Task<JobSchedule> CreateInitialAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var existingServer = await store.HasExistingDataAsync(cancellationToken).ConfigureAwait(false);
        return JobSchedule.FromLegacyOptions(options, existingServer, now);
    }

    [LoggerMessage(EventId = 87, Level = LogLevel.Warning, Message = "The stored background job schedule could not be read ({Code}); it is replaced by the default schedule.")]
    private static partial void LogStoredScheduleUnreadable(ILogger logger, string code);
}
