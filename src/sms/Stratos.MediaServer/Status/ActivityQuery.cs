// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Access;
using Stratos.Core.Playback;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Status;

/// <summary>The read model behind <c>/system/activity/history</c> and <c>/system/activity/top</c> (SSM-10.2): what was played, as numbers.</summary>
/// <param name="store">The play activity.</param>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="time">The clock.</param>
public sealed class ActivityQuery(IPlayActivityStore store, IContentAccessPolicy access, TimeProvider time)
{
    private const int TopCount = 10;
    private const int Candidates = 40;

    /// <summary>Gets whether a period is one the Dashboard offers.</summary>
    /// <param name="days">The length in days.</param>
    /// <returns><c>true</c> for 7 or 30.</returns>
    public static bool IsPeriod(int days) => days is 7 or 30;

    /// <summary>Reads plays and watch time per day, with a zero entry for each day without activity.</summary>
    /// <param name="days">The number of days, ending today (UTC).</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>One entry per day, oldest first.</returns>
    public async Task<PlayHistoryDto> GetHistoryAsync(int days, CancellationToken cancellationToken)
    {
        var today = Today();
        var first = today.AddDays(1 - days);
        var found = (await store.GetDaysAsync(first, cancellationToken).ConfigureAwait(false)).ToDictionary(each => each.Day);
        var list = new List<PlayHistoryDayDto>(days);
        for (var day = first; day <= today; day = day.AddDays(1))
        {
            found.TryGetValue(day, out var entry);
            list.Add(new PlayHistoryDayDto(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), entry.Plays, entry.WatchMs));
        }

        return new PlayHistoryDto(list);
    }

    /// <summary>Reads the most played items and the most active profiles.</summary>
    /// <param name="days">The length of the period in days, ending today (UTC).</param>
    /// <param name="viewerProfileId">The profile the admin is signed in with; items it may not see (D-13) are left out.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>Up to ten items and ten profiles.</returns>
    public async Task<TopActivityDto> GetTopAsync(int days, Guid viewerProfileId, CancellationToken cancellationToken)
    {
        var first = Today().AddDays(1 - days);
        var items = new List<TopItemDto>();
        foreach (var each in await store.GetTopItemsAsync(first, Candidates, cancellationToken).ConfigureAwait(false))
        {
            if (items.Count == TopCount)
            {
                break;
            }

            if (await access.CanSeeItemAsync(viewerProfileId, each.ItemId, cancellationToken).ConfigureAwait(false))
            {
                items.Add(new TopItemDto(each.ItemId, each.Title, each.Plays, each.WatchMs));
            }
        }

        var users = (await store.GetTopProfilesAsync(first, TopCount, cancellationToken).ConfigureAwait(false))
            .Select(each => new TopUserDto(each.ProfileId, each.Name, each.Plays, each.WatchMs))
            .ToArray();
        return new TopActivityDto(days, items, users);
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}
