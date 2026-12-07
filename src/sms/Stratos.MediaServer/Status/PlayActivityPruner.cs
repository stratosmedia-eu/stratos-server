// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.Core.Playback;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Status;

/// <summary>
/// Removes play activity older than <see cref="PlayActivityRecorder.RetentionDays"/> days once a day, whether or not anything
/// is played (SECREVIEW L6). A failed run is tried again after an hour.
/// </summary>
/// <param name="store">The activity store.</param>
/// <param name="time">The clock.</param>
/// <param name="migrations">Tells when the database is ready.</param>
/// <param name="logger">The log.</param>
internal sealed partial class PlayActivityPruner(IPlayActivityStore store, TimeProvider time, MigrationState migrations, ILogger<PlayActivityPruner> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), time, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = TimeSpan.FromDays(1);
                if (migrations.IsCompleted)
                {
                    try
                    {
                        await PruneOnceAsync(stoppingToken).ConfigureAwait(false);
                    }
                    catch (DbException exception)
                    {
                        LogPruneFailed(logger, exception);
                        wait = TimeSpan.FromHours(1);
                    }
                }

                await Task.Delay(wait, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    /// <summary>Removes the days older than the retention once.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The days removed.</returns>
    internal Task<int> PruneOnceAsync(CancellationToken cancellationToken) =>
        store.PruneAsync(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-PlayActivityRecorder.RetentionDays), cancellationToken);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Old play activity could not be removed; the next try is in an hour.")]
    private static partial void LogPruneFailed(ILogger logger, Exception exception);
}
