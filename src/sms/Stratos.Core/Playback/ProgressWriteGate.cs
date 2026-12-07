// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Playback;

/// <summary>
/// Decides whether a progress report is written to the database now or only counted (PROG-01.4): at most one write per
/// profile and item in <see cref="ProgressOptions.WriteInterval"/>, so that a client reporting every second does not write every second.
/// </summary>
/// <param name="options">The interval.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The reports in between are not stored: when the server stops, up to one interval of position is lost. A report that
/// matters (pause, stop, played) is written whatever the interval. Safe to call from several threads.
/// </remarks>
public sealed class ProgressWriteGate(ProgressOptions options, TimeProvider time)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(Guid ProfileId, Guid ItemId), DateTimeOffset> _lastWrite = [];
    private DateTimeOffset _lastCleanup;

    /// <summary>Asks whether to write a report, and counts it as written when the answer is yes.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="mustWrite">Whether the report is one that must not be dropped.</param>
    /// <returns><c>true</c> when the report is to be written now.</returns>
    public bool TryWrite(Guid profileId, Guid itemId, bool mustWrite)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            Cleanup(now);
            var key = (profileId, itemId);
            if (!mustWrite && _lastWrite.TryGetValue(key, out var last) && now - last < options.WriteInterval)
            {
                return false;
            }

            _lastWrite[key] = now;
            return true;
        }
    }

    // Entries older than ten intervals can never delay a write again; the dictionary does not grow with the history of the server.
    private void Cleanup(DateTimeOffset now)
    {
        if (now - _lastCleanup < options.WriteInterval * 10)
        {
            return;
        }

        _lastCleanup = now;
        foreach (var (key, last) in _lastWrite.ToArray())
        {
            if (now - last >= options.WriteInterval * 10)
            {
                _lastWrite.Remove(key);
            }
        }
    }
}
