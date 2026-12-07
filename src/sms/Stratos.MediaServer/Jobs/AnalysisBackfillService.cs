// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.Core.Jobs;
using Stratos.Core.Jobs.Backfill;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Jobs;

/// <summary>Takes a step of the <see cref="AnalysisBackfill"/> every few seconds: the scheduled backfill and the admin's passes (GAPS #58, TRK-05).</summary>
/// <param name="backfill">The backfill.</param>
/// <param name="jobs">The queue's options, for the rules that hold analysis back.</param>
/// <param name="schedules">Provides the persisted analysis schedule and overrides.</param>
/// <param name="options">The backfill options.</param>
/// <param name="transcodes">Tells whether a transcode runs.</param>
/// <param name="time">The clock.</param>
/// <param name="migrations">Tells when the database is ready.</param>
/// <param name="logger">The log.</param>
internal sealed partial class AnalysisBackfillService(
    AnalysisBackfill backfill,
    BackgroundJobOptions jobs,
    JobScheduleService schedules,
    AnalysisBackfillOptions options,
    ITranscodeActivity transcodes,
    TimeProvider time,
    MigrationState migrations,
    ILogger<AnalysisBackfillService> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options.Interval > TimeSpan.Zero ? options.Interval : TimeSpan.FromSeconds(30);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(interval, time, stoppingToken).ConfigureAwait(false);
                if (!migrations.IsCompleted)
                {
                    continue;
                }

                try
                {
                    var schedule = await schedules.GetAsync(stoppingToken).ConfigureAwait(false);
                    var paused = BackgroundJobPolicy.Evaluate(jobs, schedule, transcodes.ActiveTranscodes, time.GetUtcNow(), time.LocalTimeZone).IsPaused;
                    var queued = await backfill.StepAsync(paused, stoppingToken).ConfigureAwait(false);
                    if (queued > 0)
                    {
                        LogQueued(logger, queued);
                    }
                }
                catch (DbException exception)
                {
                    LogDatabaseFailed(logger, exception);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The analysis backfill queued {Count} jobs.")]
    private static partial void LogQueued(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The analysis backfill could not reach the database; it tries again.")]
    private static partial void LogDatabaseFailed(ILogger logger, Exception exception);
}
