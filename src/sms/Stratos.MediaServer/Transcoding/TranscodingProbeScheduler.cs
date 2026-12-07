// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.MediaServer.Health;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Transcoding;

/// <summary>Queues the capability probe after startup migrations have made the background-job store available.</summary>
/// <param name="queue">The persistent background-job queue.</param>
/// <param name="migrations">Tells when the database is ready.</param>
/// <param name="time">Controls the retry delay.</param>
/// <param name="environment">Prevents integration-test hosts from probing physical hardware.</param>
/// <param name="logger">Records transient queue failures.</param>
internal sealed partial class TranscodingProbeScheduler(
    IBackgroundJobQueue queue,
    MigrationState migrations,
    TimeProvider time,
    IHostEnvironment environment,
    ILogger<TranscodingProbeScheduler> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("Testing"))
        {
            return;
        }

        try
        {
            while (!migrations.IsCompleted)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), time, stoppingToken).ConfigureAwait(false);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await queue.EnqueueAsync(new BackgroundJobRequest(TranscodingProbeJobHandler.JobKind, Priority: BackgroundJobPriority.High), stoppingToken).ConfigureAwait(false);
                    return;
                }
                catch (DbException exception)
                {
                    LogEnqueueFailed(logger, exception);
                    await Task.Delay(TimeSpan.FromSeconds(5), time, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The transcoding capability probe could not be queued; it will retry.")]
    private static partial void LogEnqueueFailed(ILogger logger, Exception exception);
}
