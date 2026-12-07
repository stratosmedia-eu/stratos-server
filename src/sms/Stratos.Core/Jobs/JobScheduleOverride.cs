// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>A temporary override on the background analysis schedule (TRK-05).</summary>
/// <param name="Kind">The kind of override.</param>
/// <param name="Until">
/// When the override ends in UTC. Required for <see cref="JobScheduleOverrideKind.Pause"/>; optional for
/// <see cref="JobScheduleOverrideKind.RunNow"/> (<c>null</c> means until the analysis queue is empty).
/// </param>
public sealed record JobScheduleOverride(JobScheduleOverrideKind Kind, DateTimeOffset? Until = null)
{
    /// <summary>Gets the empty (no override) instance.</summary>
    public static JobScheduleOverride None { get; } = new(JobScheduleOverrideKind.None);

    /// <summary>Creates a "run now" override until <paramref name="until"/> (or until the queue empties when <c>null</c>).</summary>
    /// <param name="until">The UTC deadline, or <c>null</c>.</param>
    /// <returns>The override.</returns>
    public static JobScheduleOverride RunNow(DateTimeOffset? until = null) => new(JobScheduleOverrideKind.RunNow, until);

    /// <summary>Creates a "pause all" override until <paramref name="until"/>.</summary>
    /// <param name="until">The UTC deadline.</param>
    /// <returns>The override.</returns>
    public static JobScheduleOverride PauseUntil(DateTimeOffset until) => new(JobScheduleOverrideKind.Pause, until);

    /// <summary>Tells whether this override is currently active at <paramref name="utcNow"/>.</summary>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <returns><c>true</c> if active; otherwise <c>false</c>.</returns>
    public bool IsActive(DateTimeOffset utcNow) => Kind switch
    {
        JobScheduleOverrideKind.RunNow => Until is null || utcNow < Until.Value,
        JobScheduleOverrideKind.Pause => Until is { } until && utcNow < until,
        _ => false,
    };

    /// <summary>Converts this override to its API DTO when active at <paramref name="utcNow"/>, or <c>null</c> otherwise.</summary>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <returns>The DTO when active; otherwise <c>null</c>.</returns>
    public JobScheduleOverrideDto? ToDto(DateTimeOffset utcNow)
    {
        if (!IsActive(utcNow))
        {
            return null;
        }

        return Kind switch
        {
            JobScheduleOverrideKind.RunNow => new JobScheduleOverrideDto(JobScheduleOverrideMode.RunNow, Until),
            JobScheduleOverrideKind.Pause => new JobScheduleOverrideDto(JobScheduleOverrideMode.Pause, Until),
            _ => null,
        };
    }
}
