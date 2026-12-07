// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Picks the date a stored TMDb answer is fetched again (VID-02.8, D-08): spread by the request over months 1–6 for a
/// first fetch, and about six months later, less a few days of jitter, for a refresh. Never past TMDb's 6-month limit.
/// </summary>
/// <remarks>The spread uses a hash of the request, so it is stable across restarts and the same on every machine.</remarks>
internal static class TmdbRefreshSchedule
{
    /// <summary>The longest TMDb lets its data be kept; every date stays below it.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromDays(183);

    private const int FirstMinDays = 30;
    private const int FirstSpanDays = 150; // 30..179 days
    private const int RefreshDays = 180;
    private const int JitterDays = 5;      // 175..180 days

    /// <summary>Gets the date to fetch a request again.</summary>
    /// <param name="requestKey">The request, without the key.</param>
    /// <param name="fetchedAt">When TMDb answered now.</param>
    /// <param name="isFirstFetch"><c>true</c> when nothing was stored for the request before.</param>
    /// <returns>A date after <paramref name="fetchedAt"/> and before <paramref name="fetchedAt"/> plus <see cref="Limit"/>.</returns>
    public static DateTimeOffset Next(string requestKey, DateTimeOffset fetchedAt, bool isFirstFetch)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(requestKey));
        var hash = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var minutesInDay = (long)(hash % 1440);
        var days = isFirstFetch
            ? FirstMinDays + (int)(hash / 1440 % FirstSpanDays)
            : RefreshDays - (int)(hash / 1440 % JitterDays);
        return fetchedAt + TimeSpan.FromDays(days) + TimeSpan.FromMinutes(minutesInDay);
    }
}
