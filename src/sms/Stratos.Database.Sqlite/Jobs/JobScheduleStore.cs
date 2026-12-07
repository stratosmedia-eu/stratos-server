// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Jobs;
using Stratos.Core.Results;
using Stratos.Sdk.Serialization;

namespace Stratos.Database.Sqlite.Jobs;

/// <summary>The SQLite implementation of <see cref="IJobScheduleStore"/> (TRK-05).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class JobScheduleStore(IDbConnectionFactory db) : IJobScheduleStore
{
    private const string Select = """
        SELECT windows_json AS WindowsJson,
               max_concurrent_analysis_jobs AS MaxConcurrentAnalysisJobs,
               low_priority_ffmpeg AS LowPriorityFfmpeg,
               override_kind AS OverrideKind,
               override_until AS OverrideUntil,
               updated_at AS UpdatedAt
        FROM job_schedule
        WHERE id = 1
        """;

    private const string Upsert = """
        INSERT INTO job_schedule (
            id, windows_json, max_concurrent_analysis_jobs, low_priority_ffmpeg,
            override_kind, override_until, updated_at)
        VALUES (
            1, @WindowsJson, @MaxConcurrentAnalysisJobs, @LowPriorityFfmpeg,
            @OverrideKind, @OverrideUntil, @UpdatedAt)
        ON CONFLICT (id) DO UPDATE SET
            windows_json = excluded.windows_json,
            max_concurrent_analysis_jobs = excluded.max_concurrent_analysis_jobs,
            low_priority_ffmpeg = excluded.low_priority_ffmpeg,
            override_kind = excluded.override_kind,
            override_until = excluded.override_until,
            updated_at = excluded.updated_at
        """;

    /// <inheritdoc/>
    public async Task<Result<JobSchedule>> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<JobScheduleRow>(new CommandDefinition(Select, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? Result.Failure<JobSchedule>(IJobScheduleStore.NotStored) : row.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<bool> HasExistingDataAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM libraries) OR EXISTS (SELECT 1 FROM media_items)", cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task SaveAsync(JobSchedule schedule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var windowDtos = schedule.Windows.Select(window => window.ToDto()).ToArray();
        var windowsJson = JsonSerializer.Serialize(windowDtos, StratosJsonContext.Default.JobScheduleWindowDtoArray);
        var overrideKind = schedule.Override.Kind switch
        {
            JobScheduleOverrideKind.RunNow => "run_now",
            JobScheduleOverrideKind.Pause => "pause",
            _ => "none",
        };

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            Upsert,
            new
            {
                WindowsJson = windowsJson,
                schedule.MaxConcurrentAnalysisJobs,
                LowPriorityFfmpeg = schedule.LowPriorityFfmpeg ? 1 : 0,
                OverrideKind = overrideKind,
                OverrideUntil = schedule.Override.Until,
                schedule.UpdatedAt,
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private sealed class JobScheduleRow
    {
        public required string WindowsJson { get; init; }

        public int MaxConcurrentAnalysisJobs { get; init; }

        public bool LowPriorityFfmpeg { get; init; }

        public required string OverrideKind { get; init; }

        public DateTimeOffset? OverrideUntil { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public Result<JobSchedule> ToEntity()
        {
            JobScheduleWindow[] windows;
            try
            {
                var dtos = JsonSerializer.Deserialize(WindowsJson, StratosJsonContext.Default.JobScheduleWindowDtoArray) ?? [];
                windows = [.. dtos.Select(dto => new JobScheduleWindow(
                    ScheduleDaysExtensions.FromSdkDays(dto.Days),
                    TimeOnly.ParseExact(dto.Start, "HH:mm", CultureInfo.InvariantCulture),
                    TimeOnly.ParseExact(dto.End, "HH:mm", CultureInfo.InvariantCulture)))];
            }
            catch (Exception exception) when (exception is JsonException or FormatException or ArgumentException)
            {
                return Error.Unexpected("jobs.schedule.stored.windowsUnreadable", "The stored schedule windows cannot be read.");
            }

            var overrideKind = OverrideKind switch
            {
                "run_now" => JobScheduleOverrideKind.RunNow,
                "pause" => JobScheduleOverrideKind.Pause,
                _ => JobScheduleOverrideKind.None,
            };

            return JobSchedule.Create(
                windows,
                MaxConcurrentAnalysisJobs,
                LowPriorityFfmpeg,
                new JobScheduleOverride(overrideKind, OverrideUntil),
                UpdatedAt);
        }
    }
}
