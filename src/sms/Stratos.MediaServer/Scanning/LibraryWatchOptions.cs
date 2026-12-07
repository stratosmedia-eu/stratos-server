// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Scanning;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// When the server scans libraries by itself (LIB-04): on changes it is told about, and on a schedule. Read from the same
/// section as <see cref="LibraryScanOptions"/> (<c>Stratos:Scan</c>). A zero interval switches that schedule off.
/// </summary>
internal sealed record LibraryWatchOptions
{
    /// <summary>Gets whether roots whose provider can watch (local folders) are watched for changes. The default is on.</summary>
    public bool Watch { get; init; } = true;

    /// <summary>
    /// Gets how long a root must be quiet after a change before its changed folders are scanned. Changes in the quiet
    /// time are merged into one scan. The default is 10 seconds.
    /// </summary>
    public TimeSpan WatchDebounce { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets the longest a root waits after its first change before its changed folders are scanned, however long changes keep
    /// coming (a download into a library folder never goes quiet). The default is 2 minutes; zero switches the limit off.
    /// </summary>
    public TimeSpan WatchMaxWait { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets how often the list of libraries and roots is read again as a fallback, so that a root that could not be watched is
    /// tried again and an offline root is noticed. Creating, changing, or deleting a library reads them at once
    /// (<c>LibraryChanged</c>). The default is 5 minutes.
    /// </summary>
    public TimeSpan WatchRefreshInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets how often a root that is not watched (an SMB share, or a folder that could not be watched) is scanned. The
    /// default is 6 hours.
    /// </summary>
    public TimeSpan PeriodicScanInterval { get; init; } = TimeSpan.FromHours(6);

    /// <summary>
    /// Gets how often a watched root is scanned anyway, as a safety net for changes the watcher missed (a network mount
    /// changed from another machine). The default is 24 hours.
    /// </summary>
    public TimeSpan WatchedPeriodicScanInterval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets how long after a root went offline it is tried again (NSRC-05). Each further failed try doubles the wait up
    /// to <see cref="OfflineRetryMaximum"/>. The default is 30 seconds.
    /// </summary>
    public TimeSpan OfflineRetryInitial { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets the longest wait between tries of an offline root. The default is 15 minutes.</summary>
    public TimeSpan OfflineRetryMaximum { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Gets the wait before the given try of an offline root: <see cref="OfflineRetryInitial"/> doubled per earlier try, capped.</summary>
    /// <param name="attempt">How many tries since the root went offline; 0 for the first wait.</param>
    /// <returns>The wait, or <see cref="TimeSpan.Zero"/> when retries are switched off (a zero initial wait).</returns>
    public TimeSpan OfflineRetryDelay(int attempt)
    {
        if (OfflineRetryInitial <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var factor = Math.Pow(2, Math.Clamp(attempt, 0, 30));
        var ticks = Math.Min(OfflineRetryInitial.Ticks * factor, Math.Max(OfflineRetryMaximum.Ticks, OfflineRetryInitial.Ticks));
        return TimeSpan.FromTicks((long)ticks);
    }
}
