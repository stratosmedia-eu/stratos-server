// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;

namespace Stratos.Core.Database.Rows;

/// <summary>Maps the ranked item and image rows from a similarity query.</summary>
public static class SimilarItemRows
{
    /// <summary>Projects the recommendations and images from the database rows.</summary>
    /// <param name="rows">The ordered rows, empty for an absent source and containing a null item id for zero matches.</param>
    /// <returns>The recommendations, or null for an absent source.</returns>
    public static SimilarItems? ToPage(IEnumerable<(BrowseItemRow Item, ItemImageRow? Image)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var matches = rows.ToArray();
        if (matches.Length == 0)
        {
            return null;
        }

        return new SimilarItems(
            [.. matches.Select(match => match.Item).Where(item => item.Id != Guid.Empty).DistinctBy(item => item.Id).Select(item => item.ToItem())],
            [.. matches.Select(match => match.Image).OfType<ItemImageRow>()
                .DistinctBy(image => (image.ItemId, image.Type, image.Ordinal)).Select(image => image.ToImage())]);
    }
}
