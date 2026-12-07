// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>background_jobs</c> (TRK-01). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class BackgroundJobRow
{
    /// <summary>The columns in the order of the insert, for both providers.</summary>
    public const string Columns =
        "id, kind, item_id, priority, state, payload, attempts, max_attempts, error, created_at, not_before, started_at, finished_at";

    /// <summary>The parameters matching <see cref="Columns"/>.</summary>
    public const string Parameters =
        "@Id, @Kind, @ItemId, @Priority, @State, @Payload, @Attempts, @MaxAttempts, @Error, @CreatedAt, @NotBefore, @StartedAt, @FinishedAt";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the kind.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the item.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets the priority, as stored (<see cref="EnumText"/>).</summary>
    public required string Priority { get; set; }

    /// <summary>Gets or sets the state, as stored (<see cref="EnumText"/>).</summary>
    public required string State { get; set; }

    /// <summary>Gets or sets the payload.</summary>
    public string? Payload { get; set; }

    /// <summary>Gets or sets how many attempts have started.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets how many attempts the job gets.</summary>
    public int MaxAttempts { get; set; }

    /// <summary>Gets or sets the error of the last failed attempt.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets when the job was enqueued.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the earliest time it may start.</summary>
    public DateTimeOffset NotBefore { get; set; }

    /// <summary>Gets or sets when the current or last attempt started.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets when it ended for good.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Describes a job for a write statement.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The row.</returns>
    public static BackgroundJobRow From(BackgroundJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new()
        {
            Id = job.Id,
            Kind = job.Kind,
            ItemId = job.ItemId,
            Priority = EnumText.ToText(job.Priority),
            State = EnumText.ToText(job.State),
            Payload = job.Payload,
            Attempts = job.Attempts,
            MaxAttempts = job.MaxAttempts,
            Error = job.Error,
            CreatedAt = job.CreatedAt,
            NotBefore = job.NotBefore,
            StartedAt = job.StartedAt,
            FinishedAt = job.FinishedAt,
        };
    }

    /// <summary>Cuts an error text to what the table holds.</summary>
    /// <param name="error">The error.</param>
    /// <returns>At most <see cref="BackgroundJob.MaxErrorLength"/> characters.</returns>
    public static string CutError(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Length <= BackgroundJob.MaxErrorLength ? error : error[..BackgroundJob.MaxErrorLength];
    }

    /// <summary>Builds the job.</summary>
    /// <returns>The job.</returns>
    public BackgroundJob ToEntity() => new(
        Id,
        Kind,
        ItemId,
        EnumText.Parse<BackgroundJobPriority>(Priority),
        EnumText.Parse<BackgroundJobState>(State),
        Payload,
        Attempts,
        MaxAttempts,
        Error,
        CreatedAt,
        NotBefore,
        StartedAt,
        FinishedAt);
}
