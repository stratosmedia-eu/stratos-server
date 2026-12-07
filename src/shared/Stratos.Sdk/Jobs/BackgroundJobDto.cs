// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>A background job as server admins see it (<c>GET /api/v1/system/jobs</c>, the <c>JobProgress</c> event).</summary>
public sealed record BackgroundJobDto
{
    /// <summary>Gets the identifier.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the kind (<c>video.trickplay</c>), which names the plugin's handler.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the item the job is about, if any.</summary>
    public Guid? ItemId { get; init; }

    /// <summary>Gets how urgent it is.</summary>
    public required BackgroundJobPriority Priority { get; init; }

    /// <summary>Gets where it stands.</summary>
    public required BackgroundJobState State { get; init; }

    /// <summary>Gets how many attempts have started.</summary>
    public required int Attempts { get; init; }

    /// <summary>Gets how many attempts it gets.</summary>
    public required int MaxAttempts { get; init; }

    /// <summary>Gets what went wrong in the last failed attempt, if one failed.</summary>
    public string? Error { get; init; }

    /// <summary>Gets how far a running job is, from 0 to 1, when its handler reports it.</summary>
    public double? Progress { get; init; }

    /// <summary>Gets when it was put into the queue.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets the earliest time a queued job starts (later than now while it waits for another attempt).</summary>
    public required DateTimeOffset NotBefore { get; init; }

    /// <summary>Gets when the current or last attempt started.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>Gets when it succeeded or failed for good.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>Gets why background analysis is paused right now, or <c>null</c> when analysis may run (TRK-05).</summary>
    public AnalysisPauseDto? Pause { get; init; }
}
