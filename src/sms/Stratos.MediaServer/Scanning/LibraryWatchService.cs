// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Data.Common;
using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Storage;
using Stratos.MediaServer.Health;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// Scans libraries by itself (LIB-04): watches every root whose provider can watch, scans the folders that changed once a
/// root is quiet, and scans every root on a schedule (roots that cannot be watched more often).
/// </summary>
/// <param name="scopes">Creates the DI scope in which the libraries are read.</param>
/// <param name="watchers">One watcher per kind of root that can be watched.</param>
/// <param name="scans">Starts the scans, one per library at a time.</param>
/// <param name="migrations">Says when the database can be read: nothing is watched before.</param>
/// <param name="changeSignal">Says that a library was created, changed, or deleted, so the libraries are read again at once.</param>
/// <param name="options">The intervals.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger for roots that cannot be watched.</param>
/// <remarks>
/// <para>
/// The libraries are read again when a <c>LibraryChanged</c> event says that one changed, and in any case every
/// <see cref="LibraryWatchOptions.WatchRefreshInterval"/>: a new root is watched from then on, a removed one no longer, and a root that could not be watched is tried
/// again. Every scan this service starts is incremental, limited to one root (and one folder, for a change), and never
/// accepts mass-missing (LIB-03.6). A watcher that lost track causes one scan of its whole root and is started again.
/// </para>
/// <para>
/// An offline root (NSRC-05) is tried again after <see cref="LibraryWatchOptions.OfflineRetryInitial"/>, then after twice that, up to
/// <see cref="LibraryWatchOptions.OfflineRetryMaximum"/>; the scan of an offline root changes no item. The schedule is kept in memory: after a restart the first scheduled scan of each root is one interval later.</para>
/// </remarks>
internal sealed partial class LibraryWatchService(
    IServiceScopeFactory scopes,
    IEnumerable<IStorageWatcher> watchers,
    LibraryScanCoordinator scans,
    MigrationState migrations,
    LibraryChangeSignal changeSignal,
    LibraryWatchOptions options,
    TimeProvider time,
    ILogger<LibraryWatchService> logger) : BackgroundService
{
    private readonly Dictionary<StorageKind, IStorageWatcher> _watchers = watchers.ToDictionary(watcher => watcher.Kind);
    private readonly ConcurrentDictionary<(Guid LibraryId, Guid RootId), WatchedRoot> _roots = [];
    private readonly ChangeDebouncer _changes = new(options.WatchDebounce < TimeSpan.Zero ? TimeSpan.Zero : options.WatchDebounce, time, options.WatchMaxWait);

    /// <summary>Gets whether a root is being watched for changes now.</summary>
    /// <param name="rootId">The root.</param>
    /// <returns><c>true</c> when a watch on the root is running.</returns>
    public bool IsWatching(Guid rootId) => _roots.Values.Any(root => root.RootId == rootId && root.IsWatching);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Often enough that a scan starts soon after the quiet time; at most once a second.
        var tick = TimeSpan.FromTicks(Math.Clamp(options.WatchDebounce.Ticks / 4, TimeSpan.FromMilliseconds(10).Ticks, TimeSpan.FromSeconds(1).Ticks));
        using var timer = new PeriodicTimer(tick, time);
        var nextRefresh = time.GetUtcNow();
        try
        {
            do
            {
                var now = time.GetUtcNow();
                var requested = changeSignal.TryTake();
                if ((requested || now >= nextRefresh) && migrations.IsCompleted)
                {
                    await RefreshAsync(now, stoppingToken);
                    nextRefresh = now + (options.WatchRefreshInterval > TimeSpan.Zero ? options.WatchRefreshInterval : TimeSpan.FromMinutes(1));
                }

                RewatchLost();
                QueueScheduled(now);
                foreach (var request in _changes.Dispatch(request => scans.TryStart(request).IsSuccess))
                {
                    LogScanStarted(logger, request.LibraryId, request.RootId, request.Folder ?? string.Empty);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }
        finally
        {
            foreach (var root in _roots.Values)
            {
                root.StopWatching();
            }

            _roots.Clear();
        }
    }

    private async Task RefreshAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<LibraryDto> libraries;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            libraries = await scope.ServiceProvider.GetRequiredService<ILibraryQueries>().ListAsync(cancellationToken);
        }
        catch (DbException exception)
        {
            // The database is down: keep what is watched, and try again at the next refresh.
            LogRefreshFailed(logger, exception);
            return;
        }

        var current = libraries
            .SelectMany(library => (library.Roots ?? []).Where(root => root.Id is not null)
                .Select(root => (Key: (LibraryId: library.Id, RootId: root.Id!.Value), Root: root)))
            .ToDictionary(entry => entry.Key, entry => entry.Root);
        foreach (var (key, watched) in _roots.ToArray())
        {
            if (!current.TryGetValue(key, out var root) || root.Kind != watched.Kind || root.Location != watched.Location)
            {
                watched.StopWatching();
                _changes.Forget(key.LibraryId, key.RootId);
                _roots.TryRemove(key, out _);
            }
        }

        foreach (var (key, root) in current)
        {
            if (!_roots.TryGetValue(key, out var watched))
            {
                watched = new WatchedRoot(key.LibraryId, key.RootId, root.Kind, root.Location);
                _roots[key] = watched;
                await ResolveAsync(watched, cancellationToken);
                TryWatch(watched);
                watched.NextScheduledScan = FirstScheduled(now, watched, root.LastScanAt);
            }
            else if (!watched.IsWatching)
            {
                await ResolveAsync(watched, cancellationToken);
                TryWatch(watched);
            }

            UpdateHealth(watched, root.OfflineSince is not null, now);
        }
    }

    // NSRC-05: an offline root is tried again soon and then less and less often; a root that came back returns to its schedule.
    private void UpdateHealth(WatchedRoot watched, bool offline, DateTimeOffset now)
    {
        if (offline && !watched.Offline)
        {
            watched.OfflineAttempts = 0;
            watched.NextScheduledScan = OfflineDue(now, watched);
        }
        else if (!offline && watched.Offline)
        {
            watched.NextScheduledScan = Next(now, watched);
        }

        watched.Offline = offline;
    }

    private DateTimeOffset? OfflineDue(DateTimeOffset now, WatchedRoot watched)
    {
        var delay = options.OfflineRetryDelay(watched.OfflineAttempts);
        return delay > TimeSpan.Zero ? now + delay : Next(now, watched);
    }

    private void RewatchLost()
    {
        foreach (var watched in _roots.Values.Where(root => root.LostTrack))
        {
            // Once: a root that cannot be watched again now is tried at the next refresh.
            watched.LostTrack = false;
            watched.StopWatching();
            TryWatch(watched);
        }
    }

    // The root with its saved logon (GAPS #26); a root the database cannot give now is tried again at the next refresh.
    private async Task ResolveAsync(WatchedRoot watched, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var root = await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().GetRootAsync(watched.RootId, cancellationToken);
            if (root is not null)
            {
                watched.Storage = await scope.ServiceProvider.GetRequiredService<IStorageRootResolver>().ResolveAsync(root, cancellationToken);
            }
        }
        catch (DbException exception)
        {
            LogRefreshFailed(logger, exception);
        }
    }

    private void TryWatch(WatchedRoot watched)
    {
        if (!options.Watch || !_watchers.TryGetValue(watched.Kind, out var watcher))
        {
            return;
        }

        var watch = watcher.Watch(watched.Storage, change =>
        {
            if (change.Path is { } path)
            {
                _changes.Changed(watched.LibraryId, watched.RootId, path);
            }
            else
            {
                watched.LostTrack = true;
                _changes.LostTrack(watched.LibraryId, watched.RootId);
            }
        });
        if (watch.IsFailure)
        {
            if (!watched.WatchFailureLogged)
            {
                LogWatchFailed(logger, watched.RootId, watched.LibraryId, watch.Error.Code);
                watched.WatchFailureLogged = true;
            }

            return;
        }

        watched.Start(watch.Value);
    }

    private void QueueScheduled(DateTimeOffset now)
    {
        foreach (var watched in _roots.Values)
        {
            if (watched.NextScheduledScan is { } due && now >= due)
            {
                _changes.Due(watched.LibraryId, watched.RootId);
                if (watched.Offline)
                {
                    watched.OfflineAttempts++;
                }

                watched.NextScheduledScan = watched.Offline ? OfflineDue(now, watched) : Next(now, watched);
            }
        }
    }

    // GAPS #49: the schedule survives a restart. A root whose last scan is older than the interval is scanned at once.
    private DateTimeOffset? FirstScheduled(DateTimeOffset now, WatchedRoot watched, DateTimeOffset? lastScan)
    {
        var next = Next(now, watched);
        if (lastScan is not { } scanned || next is not { } due)
        {
            return next;
        }

        var dueAfterLastScan = scanned + (due - now);
        return dueAfterLastScan < now ? now : dueAfterLastScan;
    }

    private DateTimeOffset? Next(DateTimeOffset now, WatchedRoot watched)
    {
        // A network share's notifications are not guaranteed (a NAS may not report changes made on its own disks), so only a
        // local folder gets the long safety-net interval.
        var interval = watched.IsWatching && watched.Kind == StorageKind.Local ? options.WatchedPeriodicScanInterval : options.PeriodicScanInterval;
        return interval > TimeSpan.Zero ? now + interval : null;
    }

    [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Scanning library {LibraryId}, root {RootId}, folder '{Folder}' by itself.")]
    private static partial void LogScanStarted(ILogger logger, Guid libraryId, Guid? rootId, string folder);

    [LoggerMessage(EventId = 11, Level = LogLevel.Warning, Message = "Root {RootId} of library {LibraryId} cannot be watched ({Code}); it is scanned on a schedule until it can.")]
    private static partial void LogWatchFailed(ILogger logger, Guid rootId, Guid libraryId, string code);

    [LoggerMessage(EventId = 12, Level = LogLevel.Warning, Message = "The libraries could not be read to watch their roots; trying again later.")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    /// <summary>One root of one library, and its watch.</summary>
    private sealed class WatchedRoot(Guid libraryId, Guid rootId, StorageKind kind, string location)
    {
        private volatile IDisposable? _watch;
        private volatile bool _lostTrack;

        /// <summary>Gets or sets the root with its logon, as the watcher reads it.</summary>
        public StorageRoot Storage { get; set; } = new(kind, location);

        public Guid LibraryId { get; } = libraryId;

        public Guid RootId { get; } = rootId;

        public StorageKind Kind { get; } = kind;

        public string Location { get; } = location;

        public bool IsWatching => _watch is not null;

        /// <summary>Gets or sets whether the watcher lost track and must be started again. Set from a watcher thread.</summary>
        public bool LostTrack
        {
            get => _lostTrack;
            set => _lostTrack = value;
        }

        public bool WatchFailureLogged { get; set; }

        /// <summary>Gets or sets whether the root was offline at the last refresh (NSRC-05).</summary>
        public bool Offline { get; set; }

        /// <summary>Gets or sets how many scheduled tries were made since the root went offline.</summary>
        public int OfflineAttempts { get; set; }

        public DateTimeOffset? NextScheduledScan { get; set; }

        public void Start(IDisposable watch)
        {
            _watch = watch;
            _lostTrack = false;
            WatchFailureLogged = false;
        }

        public void StopWatching()
        {
            _watch?.Dispose();
            _watch = null;
        }
    }
}
