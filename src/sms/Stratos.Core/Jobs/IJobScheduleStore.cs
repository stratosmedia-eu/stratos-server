// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Jobs;

/// <summary>Persists the background analysis job schedule and temporary overrides (TRK-05).</summary>
public interface IJobScheduleStore
{
    /// <summary>Gets the error that <see cref="GetAsync"/> returns when no schedule has been saved yet.</summary>
    static Error NotStored { get; } = Error.NotFound("jobs.schedule.notStored", "No job schedule has been saved yet.");

    /// <summary>Loads the stored schedule.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The stored schedule; a <see cref="ErrorKind.NotFound"/> failure (<see cref="NotStored"/>) when none has been saved yet; or
    /// another failure when the stored row cannot be read (a damaged or hand-edited row).
    /// </returns>
    Task<Result<JobSchedule>> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Tells whether this server already has data from before the schedule existed: at least one library or media item.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the server has a library or an item; <c>false</c> for a new server.</returns>
    Task<bool> HasExistingDataAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the schedule, creating or replacing the single stored row.</summary>
    /// <param name="schedule">The schedule to persist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when saved.</returns>
    Task SaveAsync(JobSchedule schedule, CancellationToken cancellationToken = default);
}
