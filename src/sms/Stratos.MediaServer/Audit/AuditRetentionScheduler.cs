// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Health;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Audit;

/// <summary>Queues the audit retention job once a day, the first time a minute after the database is ready.</summary>
/// <param name="queue">The background job queue.</param>
/// <param name="time">The clock.</param>
/// <param name="migrations">Tells when the database is ready.</param>
/// <param name="logger">The log.</param>
internal sealed partial class AuditRetentionScheduler(IBackgroundJobQueue queue, TimeProvider time, MigrationState migrations, ILogger<AuditRetentionScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromDays(1);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), time, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (migrations.IsCompleted)
                {
                    try
                    {
                        await queue.EnqueueAsync(new BackgroundJobRequest(AuditRetentionJobHandler.JobKind, null, BackgroundJobPriority.Low), stoppingToken).ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // A failed enqueue must not stop the daily schedule; the next day tries again.
                    catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                    {
                        LogEnqueueFailed(logger, exception);
                    }
                }

                await Task.Delay(_interval, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The audit retention job could not be queued; the next try is in a day.")]
    private static partial void LogEnqueueFailed(ILogger logger, Exception exception);
}
