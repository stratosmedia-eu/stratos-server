// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Querying/ThemeMediaResult.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>Theme songs or theme videos of an item. Stratos has none, so the page is always empty.</summary>
/// <param name="Items">The theme items.</param>
/// <param name="TotalRecordCount">How many there are.</param>
/// <param name="StartIndex">The index of the first item.</param>
/// <param name="OwnerId">The item the themes belong to.</param>
internal sealed record ThemeMediaResult(IReadOnlyList<BaseItemDto> Items, int TotalRecordCount, int StartIndex, Guid OwnerId)
{
    /// <summary>Creates the empty result for an item.</summary>
    /// <param name="ownerId">The item.</param>
    /// <returns>A result with no items.</returns>
    public static ThemeMediaResult Empty(Guid ownerId) => new([], 0, 0, ownerId);
}
