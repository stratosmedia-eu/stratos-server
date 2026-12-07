// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>One job of the background queue as it is stored (TRK-01, GLOSSARY: background job).</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Kind">The kind, which names its handler.</param>
/// <param name="ItemId">The item it is about, if any.</param>
/// <param name="Priority">How urgent it is.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Payload">The data it was enqueued with, if any.</param>
/// <param name="Attempts">How many attempts have started (a paused attempt does not count).</param>
/// <param name="MaxAttempts">How many attempts it gets.</param>
/// <param name="Error">What went wrong in the last failed attempt, if one failed.</param>
/// <param name="CreatedAt">When it was enqueued.</param>
/// <param name="NotBefore">The earliest time it may start.</param>
/// <param name="StartedAt">When the current or last attempt started.</param>
/// <param name="FinishedAt">When it succeeded or failed for good.</param>
public sealed record BackgroundJob(
    Guid Id,
    string Kind,
    Guid? ItemId,
    BackgroundJobPriority Priority,
    BackgroundJobState State,
    string? Payload,
    int Attempts,
    int MaxAttempts,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset NotBefore,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? FinishedAt = null)
{
    /// <summary>The longest error text stored; a longer one is cut.</summary>
    public const int MaxErrorLength = 2_000;

    /// <summary>Converts the job to the API contract.</summary>
    /// <param name="progress">How far a running job is, if its handler reported it.</param>
    /// <param name="pause">Why background analysis is paused right now, or <c>null</c> when analysis may run.</param>
    /// <returns>The job as server admins see it.</returns>
    public BackgroundJobDto ToDto(double? progress = null, AnalysisPauseDto? pause = null) => new()
    {
        Id = Id,
        Kind = Kind,
        ItemId = ItemId,
        Priority = Priority,
        State = State,
        Attempts = Attempts,
        MaxAttempts = MaxAttempts,
        Error = Error,
        Progress = State == BackgroundJobState.Running ? progress : null,
        CreatedAt = CreatedAt,
        NotBefore = NotBefore,
        StartedAt = StartedAt,
        FinishedAt = FinishedAt,
        Pause = pause,
    };
}
