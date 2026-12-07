// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Plugin.Podcasts.Data;

namespace Stratos.Plugin.Podcasts.Refresh;

/// <summary>
/// Refreshes the feeds that are due, one after the other, every <see cref="PodcastOptions.CheckInterval"/>. Stands in for
/// the background job queue (TRK-01) until there is one; off with <c>Plugins:podcasts:RefreshEnabled=false</c>, and not
/// registered at all when the plugin is switched off.
/// </summary>
/// <param name="scopes">Opens one scope per round for the refresh handler (it publishes events, which are scoped).</param>
/// <param name="time">The clock.</param>
/// <param name="options">The plugin's settings.</param>
/// <param name="logger">Logs refresh failures.</param>
internal sealed partial class PodcastRefreshWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<PodcastOptions> options,
    ILogger<PodcastRefreshWorker> logger) : BackgroundService
{
    /// <summary>The most feeds refreshed in one round; the rest are due at the next.</summary>
    public const int BatchSize = 20;

    /// <summary>Runs one round: refreshes every due feed, up to <see cref="BatchSize"/>.</summary>
    /// <param name="cancellationToken">Token to cancel the round.</param>
    /// <returns>How many feeds were refreshed successfully.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IPodcastStore>();
        var refresher = scope.ServiceProvider.GetRequiredService<RefreshPodcastHandler>();
        var refreshed = 0;
        foreach (var show in await store.ListDueAsync(time.GetUtcNow(), BatchSize, cancellationToken).ConfigureAwait(false))
        {
            var result = await refresher.RefreshAsync(show.ShowId, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                refreshed++;
            }
            else
            {
                LogRefreshFailed(show.ShowId, result.Error.Code);
            }
        }

        return refreshed;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.RefreshEnabled)
        {
            return;
        }

        var interval = options.Value.CheckInterval >= TimeSpan.FromSeconds(10) ? options.Value.CheckInterval : new PodcastOptions().CheckInterval;
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (DbException exception)
                {
                    // The database is not there yet (migrations still running) or is down: try again at the next tick.
                    LogDatabaseUnavailable(exception);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The feed of podcast {ShowId} could not be refreshed ({Code}); it is tried again later.")]
    private partial void LogRefreshFailed(Guid showId, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Podcast feeds could not be refreshed: the database is unavailable.")]
    private partial void LogDatabaseUnavailable(Exception exception);
}
