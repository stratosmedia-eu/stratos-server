// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Playback;

/// <summary>One UTC day of play activity, summed over every profile and item (SSM-10.2).</summary>
/// <param name="Day">The UTC day.</param>
/// <param name="Plays">The plays that started that day.</param>
/// <param name="WatchMs">The milliseconds watched that day.</param>
public readonly record struct PlayActivityDay(DateOnly Day, int Plays, long WatchMs);

/// <summary>An item's plays and watch time over a period, with its title (for the admin's top list).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Title">The item's title.</param>
/// <param name="Plays">The plays in the period.</param>
/// <param name="WatchMs">The milliseconds watched in the period.</param>
public readonly record struct PlayActivityItem(Guid ItemId, string Title, int Plays, long WatchMs);

/// <summary>A profile's plays and watch time over a period, with its name.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="Name">The profile's name.</param>
/// <param name="Plays">The plays in the period.</param>
/// <param name="WatchMs">The milliseconds watched in the period.</param>
public readonly record struct PlayActivityProfile(Guid ProfileId, string Name, int Plays, long WatchMs);

/// <summary>
/// Stores what was played as totals per UTC day: server-wide, per item (no profile) and per profile (no item), numbers
/// only, so nothing links a profile to a title (SECREVIEW M1, D-25). It is the source of the admin
/// Dashboard's history and top lists, not of any user-facing watch history; those are the playback states.
/// </summary>
public interface IPlayActivityStore
{
    /// <summary>Adds plays and watch time to a profile's item on a day.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <param name="day">The UTC day.</param>
    /// <param name="plays">The plays to add.</param>
    /// <param name="watchMs">The milliseconds watched to add.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the numbers are stored.</returns>
    Task AddAsync(Guid profileId, Guid mediaItemId, DateOnly day, int plays, long watchMs, CancellationToken cancellationToken = default);

    /// <summary>Gets the days from <paramref name="from"/> on that have activity, oldest first.</summary>
    /// <param name="from">The first UTC day.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The days with at least one play; days without activity are not listed.</returns>
    Task<IReadOnlyList<PlayActivityDay>> GetDaysAsync(DateOnly from, CancellationToken cancellationToken = default);

    /// <summary>Gets the most played items from <paramref name="from"/> on.</summary>
    /// <param name="from">The first UTC day.</param>
    /// <param name="limit">The most rows to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The items by plays, then watch time, most first.</returns>
    Task<IReadOnlyList<PlayActivityItem>> GetTopItemsAsync(DateOnly from, int limit, CancellationToken cancellationToken = default);

    /// <summary>Gets the profiles that played most from <paramref name="from"/> on.</summary>
    /// <param name="from">The first UTC day.</param>
    /// <param name="limit">The most rows to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The profiles by watch time, then plays, most first.</returns>
    Task<IReadOnlyList<PlayActivityProfile>> GetTopProfilesAsync(DateOnly from, int limit, CancellationToken cancellationToken = default);

    /// <summary>Removes the days before <paramref name="before"/>.</summary>
    /// <param name="before">The first UTC day to keep.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The rows removed.</returns>
    Task<int> PruneAsync(DateOnly before, CancellationToken cancellationToken = default);
}
