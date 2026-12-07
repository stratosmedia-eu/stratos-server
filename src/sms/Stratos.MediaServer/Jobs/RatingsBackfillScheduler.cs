// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.Core.Server;
using Stratos.MediaServer.Health;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Jobs;

/// <summary>Queues the rating backfill once after the database migrations are ready.</summary>
/// <param name="queue">The persistent background job queue.</param>
/// <param name="settings">Stores the one-time marker.</param>
/// <param name="time">The clock for the setting change.</param>
/// <param name="migrations">Tells when migrations are complete.</param>
/// <param name="logger">The log.</param>
internal sealed partial class RatingsBackfillScheduler(
    IBackgroundJobQueue queue,
    IServerSettingStore settings,
    TimeProvider time,
    MigrationState migrations,
    ILogger<RatingsBackfillScheduler> logger) : BackgroundService
{
    /// <summary>The server setting that records the initial enqueue.</summary>
    public const string MarkerKey = "ratings.backfill";

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (await TryScheduleAsync(stoppingToken).ConfigureAwait(false))
                    {
                        return;
                    }
                }
                catch (DbException exception)
                {
                    LogDatabaseFailed(logger, exception);
                    await Task.Delay(TimeSpan.FromSeconds(30), time, stoppingToken).ConfigureAwait(false);
                }

                await Task.Delay(TimeSpan.FromSeconds(1), time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    internal async Task<bool> TryScheduleAsync(CancellationToken cancellationToken = default)
    {
        if (!migrations.IsCompleted)
        {
            return false;
        }

        if (await settings.GetAsync(MarkerKey, cancellationToken).ConfigureAwait(false) is { JsonValue: "1" })
        {
            return true;
        }

        await queue.EnqueueAsync(
            new BackgroundJobRequest(RatingsBackfillJobHandler.JobKind, Priority: BackgroundJobPriority.Low),
            cancellationToken).ConfigureAwait(false);
        await settings.SetAsync(new ServerSetting(MarkerKey, "1"), time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        LogQueued(logger);
        return true;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The initial rating backfill was queued.")]
    private static partial void LogQueued(ILogger logger);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The initial rating backfill could not reach the database; it will retry.")]
    private static partial void LogDatabaseFailed(ILogger logger, Exception exception);
}
