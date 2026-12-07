// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Queries;

/// <summary>What an item browse query can order by (a closed list: the provider maps each to a column).</summary>
public enum BrowseSortField
{
    /// <summary>The sort title, in the order people read it.</summary>
    Title,

    /// <summary>When the item was added to the library.</summary>
    DateAdded,

    /// <summary>The year of release; items without one come last.</summary>
    Year,

    /// <summary>The number among the siblings (the episode in its season); items without one come last.</summary>
    IndexNumber,

    /// <summary>The number of the parent among its siblings (the season of an episode); items without one come last.</summary>
    ParentIndexNumber,

    /// <summary>When the profile last played the item; items never played come last.</summary>
    LastPlayed,

    /// <summary>The community rating (0 to 10) of the item's texts; items without one come last (CAPI-19).</summary>
    CommunityRating,

    /// <summary>The running time in milliseconds; items without one come last (CAPI-19).</summary>
    Duration,

    /// <summary>No fixed order.</summary>
    Random,

    /// <summary>The premiere date, or January 1 of the release year when only the year is known.</summary>
    ReleaseDate,

    /// <summary>The number of times the asking profile finished playback of the item.</summary>
    PlayCount,
}

/// <summary>One sort key of an item browse query.</summary>
/// <param name="Field">What to order by.</param>
/// <param name="Descending">Whether the order is reversed.</param>
public readonly record struct BrowseSort(BrowseSortField Field, bool Descending = false);
