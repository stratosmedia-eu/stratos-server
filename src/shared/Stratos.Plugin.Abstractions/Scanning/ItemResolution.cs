// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>What an <see cref="IItemResolver"/> made of one scan entry.</summary>
/// <param name="Item">The item the entry belongs to.</param>
public sealed record ItemResolution(ItemIdentity Item)
{
    /// <summary>
    /// Gets the position of this file when one item is split over several (<c>cd1</c>, <c>part2</c>),
    /// starting at 1; <c>null</c> for an item in one file.
    /// </summary>
    public int? PartNumber { get; init; }

    /// <summary>
    /// Gets the name of this version when the same item exists in several files ("Director's Cut",
    /// "1080p"); <c>null</c> when the file name names none.
    /// </summary>
    public string? VersionName { get; init; }

    /// <summary>
    /// Gets the names of the grouping folders above the item (<c>Korean</c> in <c>Korean/Movie (2020)/Movie.mkv</c>),
    /// outermost first, without id tags; empty when there are none. The server keeps them as the item's folder tags.
    /// </summary>
    public IReadOnlyList<string> FolderTags { get; init => field = value ?? []; } = [];
}
