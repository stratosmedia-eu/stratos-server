// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>The background analysis job schedule and current override/pause state (<c>GET/PUT /api/v1/system/jobs/schedule</c>, TRK-05).</summary>
public sealed record JobScheduleDto
{
    /// <summary>Gets the allowed local-time windows (overlaps merged).</summary>
    public IReadOnlyList<JobScheduleWindowDto> Windows { get; init => field = value ?? []; } = [];

    /// <summary>Gets how many background analysis jobs may run at the same time.</summary>
    public required int MaxConcurrentAnalysisJobs { get; init; }

    /// <summary>Gets whether background analysis runs FFmpeg at lower OS priority (nice 10 / below normal).</summary>
    public required bool LowPriorityFfmpeg { get; init; }

    /// <summary>Gets the active schedule override, if any.</summary>
    public JobScheduleOverrideDto? Override { get; init; }

    /// <summary>Gets why analysis is paused right now, or <c>null</c> when analysis may run.</summary>
    public AnalysisPauseDto? Pause { get; init; }

    /// <summary>Gets when the schedule was last updated, in UTC.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>One local-time window during which background analysis may run (TRK-05).</summary>
public sealed record JobScheduleWindowDto
{
    /// <summary>Gets the days of the week on which this window starts.</summary>
    public IReadOnlyList<ScheduleDay> Days { get; init => field = value ?? []; } = [];

    /// <summary>Gets the start time in the server's local time (<c>HH:mm</c>).</summary>
    public required string Start { get; init; }

    /// <summary>Gets the end time in the server's local time (<c>HH:mm</c>); may be earlier than <see cref="Start"/> to cross midnight.</summary>
    public required string End { get; init; }
}

/// <summary>An active temporary override on the background analysis schedule (TRK-05).</summary>
/// <param name="Mode">Whether the override forces running now or pausing.</param>
/// <param name="Until">When the override ends in UTC, or <c>null</c> when <see cref="JobScheduleOverrideMode.RunNow"/> runs until the queue is empty.</param>
public sealed record JobScheduleOverrideDto(JobScheduleOverrideMode Mode, DateTimeOffset? Until = null);
