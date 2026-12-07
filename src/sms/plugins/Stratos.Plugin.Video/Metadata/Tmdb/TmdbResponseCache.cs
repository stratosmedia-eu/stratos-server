// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// A small in-memory cache of TMDb answers with an expiry per entry and a ceiling on the number of entries.
/// </summary>
/// <remarks>
/// Memory only: a restart starts empty; <see cref="TmdbClient"/> keeps the answers across restarts in the provider response store (GAPS #10), which keeps the
/// 6-month limit of TMDb's terms through the stored fetch time. Thread-safe.
/// </remarks>
internal sealed class TmdbResponseCache(TimeProvider clock, int maxEntries)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Looks an answer up.</summary>
    /// <param name="key">The request, without the key.</param>
    /// <param name="value">The stored answer when found and not expired.</param>
    /// <returns><c>true</c> when a fresh answer was stored.</returns>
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

    /// <summary>Stores an answer, replacing an older one for the same request.</summary>
    /// <param name="key">The request, without the key.</param>
    /// <param name="value">The answer; <c>null</c> stands for "TMDb does not know".</param>
    /// <param name="lifetime">How long it stays.</param>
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
                Trim();
            }
        }
    }

    // Called under the lock when over the ceiling: expired entries first, then the ones that expire
    // soonest (about the ones stored first), with a tenth of the ceiling as slack so that not every
    // insert trims.
    private void Trim()
    {
        var now = clock.GetUtcNow();
        foreach (var key in _entries.Where(pair => pair.Value.ExpiresAt <= now).Select(pair => pair.Key).ToArray())
        {
            _entries.Remove(key);
        }

        var excess = _entries.Count - maxEntries;
        if (excess <= 0)
        {
            return;
        }

        foreach (var key in _entries.OrderBy(pair => pair.Value.ExpiresAt).Take(excess + (maxEntries / 10)).Select(pair => pair.Key).ToArray())
        {
            _entries.Remove(key);
        }
    }

    private readonly record struct Entry(object? Value, DateTimeOffset ExpiresAt);
}
