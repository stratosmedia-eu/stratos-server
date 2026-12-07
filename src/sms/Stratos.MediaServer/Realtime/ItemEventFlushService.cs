// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries.Queries;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Realtime;

/// <summary>
/// Sends the item events of the <see cref="ItemEventBuffer"/> to the hub groups of their libraries, once a second, at most
/// <see cref="MaxEventsPerLibraryPerFlush"/> per library (GAPS #55).
/// </summary>
/// <remarks>
/// The audience is the library's group (the profiles that may see the library, D-13) plus the admins group, as for
/// <c>LibraryScanProgress</c>, except for a home-video library: its items are private to the owner and the people it is
/// shared with (HOMEVID), so the admins group is left out. Changes beyond the cap of a flush are dropped: a client that
/// misses an event still refreshes when the scan ends (<c>LibraryScanProgress</c>), which is the fallback that keeps a
/// first scan of a large library from flooding the sockets. The summaries carry no profile data.
/// </remarks>
internal sealed partial class ItemEventFlushService(
    ItemEventBuffer buffer,
    IServiceScopeFactory scopes,
    IHubContext<StratosHub, IStratosClient> hub,
    TimeProvider time,
    ILogger<ItemEventFlushService> logger) : BackgroundService
{
    /// <summary>How often the buffer is flushed.</summary>
    public static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>The most item events one library sends in one flush.</summary>
    public const int MaxEventsPerLibraryPerFlush = 100;

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FlushInterval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }
    }

    /// <summary>Sends everything that is waiting.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the batch is sent.</returns>
    internal async Task FlushAsync(CancellationToken cancellationToken)
    {
        var changes = buffer.Drain();
        if (changes.Count == 0)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var items = scope.ServiceProvider.GetRequiredService<IMediaItemQueries>();
            var libraries = scope.ServiceProvider.GetRequiredService<ILibraryQueries>();
            foreach (var library in changes.GroupBy(change => change.LibraryId))
            {
                var all = library.ToArray();
                var batch = all.Take(MaxEventsPerLibraryPerFlush).ToArray();
                var dropped = all.Length - batch.Length;
                if (dropped > 0)
                {
                    LogDropped(logger, library.Key, dropped);
                }

                var groups = await GroupsAsync(libraries, library.Key, cancellationToken);
                var wanted = batch.Where(change => change.Change != ItemChange.Removed).Select(change => change.ItemId).ToArray();
                var summaries = (await items.GetSummariesAsync(wanted, cancellationToken)).ToDictionary(summary => summary.Id);
                foreach (var change in batch)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (change.Change == ItemChange.Removed)
                    {
                        await hub.Clients.Groups(groups).ItemRemoved(change.ItemId);
                    }
                    else if (summaries.TryGetValue(change.ItemId, out var summary))
                    {
                        await (change.Change == ItemChange.Added
                            ? hub.Clients.Groups(groups).ItemAdded(summary)
                            : hub.Clients.Groups(groups).ItemUpdated(summary));
                    }
                }
            }
        }
        catch (DbException exception)
        {
            // The database is down: the events are lost, and the scan-end refresh covers the clients.
            LogFlushFailed(logger, exception);
        }
    }

    private static async Task<IReadOnlyList<string>> GroupsAsync(ILibraryQueries libraries, Guid libraryId, CancellationToken cancellationToken)
    {
        var library = await libraries.GetByIdAsync(libraryId, cancellationToken);
        return library?.Content == LibraryContent.HomeVideos ? [HubGroups.Library(libraryId)] : HubGroups.ForLibraryEvent(libraryId);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Library {LibraryId}: {Dropped} item events dropped from one batch; clients refresh when the scan ends.")]
    private static partial void LogDropped(ILogger logger, Guid libraryId, int dropped);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Item events could not be sent because the database failed.")]
    private static partial void LogFlushFailed(ILogger logger, DbException exception);
}
