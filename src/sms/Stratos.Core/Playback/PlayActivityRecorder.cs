// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;

namespace Stratos.Core.Playback;

/// <summary>
/// Turns progress reports into plays and watch time for <see cref="IPlayActivityStore"/> (SSM-10.2). A report that comes
/// long after the previous one, or from a clearly different position, starts a new play; otherwise the time between two
/// reports counts as watched, never more than the wall-clock time that passed.
/// </summary>
/// <remarks>
/// Counting is a side effect of playback: a database error while storing is counted in <see cref="FailedWrites"/> and
/// never reaches the caller (SECREVIEW L6). Pruning is not done here; <see cref="IPlayActivityStore.PruneAsync"/> runs
/// from a daily service, so it needs no traffic.
/// </remarks>
/// <param name="store">The activity store.</param>
/// <param name="time">The clock.</param>
public sealed class PlayActivityRecorder(IPlayActivityStore store, TimeProvider time)
{
    /// <summary>Gets how long after its last report a play counts as ended.</summary>
    public static readonly TimeSpan PlayGap = TimeSpan.FromMinutes(10);

    /// <summary>Gets how long the activity is kept, in days.</summary>
    public const int RetentionDays = 90;

    private const long FlushAfterMs = 10_000;

    /// <summary>Gets how many times storing the numbers failed since the server started.</summary>
    public long FailedWrites => Interlocked.Read(ref _failedWrites);

    private readonly Lock _lock = new();
    private readonly Dictionary<(Guid ProfileId, Guid ItemId), Track> _tracks = [];
    private long _failedWrites;
    private DateOnly _lastClean;

    /// <summary>Notes a progress report.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="positionMs">The reported position.</param>
    /// <param name="isPaused">Whether playback is paused (pending time is stored then).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when any due numbers are stored.</returns>
    public async Task RecordAsync(Guid profileId, Guid itemId, long positionMs, bool isPaused, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        var plays = 0;
        var watch = 0L;
        lock (_lock)
        {
            var key = (profileId, itemId);
            if (!_tracks.TryGetValue(key, out var track) || now - track.LastAt > PlayGap)
            {
                plays = 1;
                _tracks[key] = new Track(positionMs, now, 0);
            }
            else
            {
                var gained = Math.Clamp(positionMs - track.LastPositionMs, 0, (long)(now - track.LastAt).TotalMilliseconds);
                var pending = track.PendingMs + gained;
                if (pending >= FlushAfterMs || isPaused)
                {
                    watch = pending;
                    pending = 0;
                }

                _tracks[key] = new Track(positionMs, now, pending);
            }

            if (_lastClean != day)
            {
                _lastClean = day;
                foreach (var stale in _tracks.Where(each => now - each.Value.LastAt > PlayGap).Select(each => each.Key).ToArray())
                {
                    _tracks.Remove(stale);
                }
            }
        }

        if (plays > 0 || watch > 0)
        {
            try
            {
                await store.AddAsync(profileId, itemId, day, plays, watch, cancellationToken).ConfigureAwait(false);
            }
            catch (DbException)
            {
                Interlocked.Increment(ref _failedWrites);
            }
        }
    }

    private readonly record struct Track(long LastPositionMs, DateTimeOffset LastAt, long PendingMs);
}
