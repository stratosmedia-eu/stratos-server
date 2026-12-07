// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Metadata;

/// <summary>
/// A bounded in-memory cache of answers from an outside service, each with its own lifetime, so a scan of many tracks
/// of one album asks once. A <c>null</c> value caches "nothing found".
/// </summary>
/// <param name="clock">The clock.</param>
/// <param name="maxEntries">The most entries kept; 0 turns the cache off.</param>
internal sealed class ResponseCache(TimeProvider clock, int maxEntries)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Looks up an answer that has not expired.</summary>
    /// <param name="key">The request.</param>
    /// <param name="value">The answer, <c>null</c> for "nothing found".</param>
    /// <returns><c>true</c> when the cache holds an answer.</returns>
    public bool TryGet(string key, out object? value)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                if (entry.ExpiresAt > clock.GetUtcNow())
                {
                    value = entry.Value;
                    return true;
                }

                _entries.Remove(key);
            }
        }

        value = null;
        return false;
    }

    /// <summary>Keeps an answer.</summary>
    /// <param name="key">The request.</param>
    /// <param name="value">The answer, <c>null</c> for "nothing found".</param>
    /// <param name="lifetime">How long it is kept; zero or less keeps nothing.</param>
    public void Set(string key, object? value, TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero || maxEntries <= 0)
        {
            return;
        }

        lock (_gate)
        {
            _entries[key] = new Entry(value, clock.GetUtcNow() + lifetime);
            if (_entries.Count > maxEntries)
            {
                // The entries that expire soonest go, with a tenth of the ceiling as slack.
                foreach (var stale in _entries.OrderBy(pair => pair.Value.ExpiresAt).Take(_entries.Count - maxEntries + (maxEntries / 10)).Select(pair => pair.Key).ToArray())
                {
                    _entries.Remove(stale);
                }
            }
        }
    }

    private readonly record struct Entry(object? Value, DateTimeOffset ExpiresAt);
}
