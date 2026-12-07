// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.MediaServer.Status;

/// <summary>
/// Counts the bytes the server sends to players and reports the rate of the last few seconds (SSM-10.2). Memory only:
/// nothing is stored, and a restart starts at zero. Streaming sessions are counted per session; direct play, which has no
/// session, in one bucket.
/// </summary>
/// <param name="time">The clock.</param>
public sealed class BandwidthMeter(TimeProvider time)
{
    /// <summary>The window the rate is averaged over.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, Counter> _sessions = new();
    private readonly Counter _direct = new();

    /// <summary>Notes bytes sent for a streaming session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="bytes">The bytes sent.</param>
    public void RecordSession(Guid sessionId, long bytes) => _sessions.GetOrAdd(sessionId, _ => new Counter()).Add(time.GetUtcNow(), bytes);

    /// <summary>Notes bytes sent for direct play.</summary>
    /// <param name="bytes">The bytes sent.</param>
    public void RecordDirect(long bytes) => _direct.Add(time.GetUtcNow(), bytes);

    /// <summary>Forgets a session that ended.</summary>
    /// <param name="sessionId">The session.</param>
    public void Forget(Guid sessionId) => _sessions.TryRemove(sessionId, out _);

    /// <summary>Forgets every session counter whose session is not in <paramref name="liveSessions"/> (SECREVIEW L4).</summary>
    /// <param name="liveSessions">The sessions that still exist.</param>
    /// <returns>How many counters were removed.</returns>
    public int Retain(IReadOnlySet<Guid> liveSessions)
    {
        ArgumentNullException.ThrowIfNull(liveSessions);
        var removed = 0;
        foreach (var id in _sessions.Keys)
        {
            if (!liveSessions.Contains(id) && _sessions.TryRemove(id, out _))
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Gets the rate and total of one session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>Bytes per second over the window and bytes in total; zeros for a session nothing was sent to.</returns>
    public (long BytesPerSecond, long Total) ForSession(Guid sessionId) =>
        _sessions.TryGetValue(sessionId, out var counter) ? counter.Read(time.GetUtcNow()) : (0, 0);

    /// <summary>Gets the direct-play rate.</summary>
    /// <returns>Bytes per second over the window.</returns>
    public long DirectBytesPerSecond() => _direct.Read(time.GetUtcNow()).BytesPerSecond;

    private sealed class Counter
    {
        private readonly Lock _lock = new();
        private readonly Queue<(DateTimeOffset At, long Bytes)> _samples = new();
        private long _total;

        public void Add(DateTimeOffset now, long bytes)
        {
            if (bytes <= 0)
            {
                return;
            }

            lock (_lock)
            {
                _total += bytes;
                _samples.Enqueue((now, bytes));
                Trim(now);
            }
        }

        public (long BytesPerSecond, long Total) Read(DateTimeOffset now)
        {
            lock (_lock)
            {
                Trim(now);
                return ((long)(_samples.Sum(each => each.Bytes) / Window.TotalSeconds), _total);
            }
        }

        private void Trim(DateTimeOffset now)
        {
            while (_samples.Count > 0 && now - _samples.Peek().At > Window)
            {
                _samples.Dequeue();
            }
        }
    }
}
