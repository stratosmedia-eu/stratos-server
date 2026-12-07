// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Plugin.JellyfinCompat.Playback;

/// <summary>
/// Lets the subtitle profiles of a Jellyfin app be logged once per device instead of at every <c>PlaybackInfo</c> request
/// (GAPS #93). It keeps the device id and the profile text in memory only; neither is written anywhere.
/// </summary>
internal static class CompatSubtitleProfileLogGate
{
    // Devices are few (a household); the cap only keeps a flood of made-up ids from growing the table.
    private const int MaxDevices = 512;

    private static readonly ConcurrentDictionary<string, string> _seen = new(StringComparer.Ordinal);

    /// <summary>Tells whether a device's subtitle profiles are new (first time seen, or changed since the last time).</summary>
    /// <param name="deviceId">The device id the app sent, or <c>null</c> (then every call counts as new).</param>
    /// <param name="profiles">The profiles as text, such as <c>vtt:External,ass:External</c>.</param>
    /// <returns><c>true</c> when the line should be logged.</returns>
    public static bool ShouldLog(string? deviceId, string profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        if (string.IsNullOrEmpty(deviceId))
        {
            return true;
        }

        if (_seen.TryGetValue(deviceId, out var last))
        {
            return last != profiles && _seen.TryUpdate(deviceId, profiles, last);
        }

        return _seen.Count >= MaxDevices || _seen.TryAdd(deviceId, profiles);
    }
}
