// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, the fields the browsing clients read, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Dto/UserItemDataDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A user's state for one item. <see cref="Key"/> is always present: clients read it without a check.</summary>
/// <param name="Key">An identifier of the item for the user's data (Stratos uses the item id).</param>
/// <param name="ItemId">The item.</param>
/// <param name="PlaybackPositionTicks">The position in ticks (1 tick is 100 ns).</param>
/// <param name="PlayCount">The number of times the profile finished playback of the item.</param>
/// <param name="IsFavorite">Whether the profile marked the item as a favorite.</param>
/// <param name="Played">Whether the item is played.</param>
internal sealed record UserItemDataDto(string Key, Guid ItemId, long PlaybackPositionTicks, int PlayCount, bool IsFavorite, bool Played)
{
    /// <summary>Gets the share of the item played, in percent; only for an item in progress.</summary>
    public double? PlayedPercentage { get; init; }

    /// <summary>Gets the episodes not played yet, for a series or season.</summary>
    public int? UnplayedItemCount { get; init; }

    /// <summary>Gets when the item was last played.</summary>
    public DateTimeOffset? LastPlayedDate { get; init; }

    /// <summary>Gets the thumbs the profile gave: <see langword="true"/> up, <see langword="false"/> down, <see langword="null"/> none or a middling rating.</summary>
    public bool? Likes { get; init; }

    /// <summary>Gets the profile's personal rating, 1 to 10, or <see langword="null"/> when it gave none.</summary>
    public double? Rating { get; init; }
}
