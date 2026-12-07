// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>
/// Numbers the external subtitles of an item in the one track list with the streams of its file (SUB-01.2): they follow
/// the file's own streams, in the order of their paths, so an index stays the same until a file is added or removed.
/// </summary>
public static class SubtitleTrackIndex
{
    /// <summary>Gets the indexes of external subtitles, in the order of <paramref name="paths"/>.</summary>
    /// <param name="embeddedIndexes">The stream indexes of the item's file.</param>
    /// <param name="paths">The paths of the external subtitles, already ordered.</param>
    /// <returns>One index per path: one more than the highest embedded index, then upwards.</returns>
    public static IReadOnlyList<int> Assign(IEnumerable<int> embeddedIndexes, IReadOnlyCollection<string> paths)
    {
        ArgumentNullException.ThrowIfNull(embeddedIndexes);
        ArgumentNullException.ThrowIfNull(paths);
        var first = embeddedIndexes.DefaultIfEmpty(-1).Max() + 1;
        return [.. Enumerable.Range(first, paths.Count)];
    }
}
