// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;

namespace Stratos.Core.Items.Queries;

/// <summary>Recommendations and the artwork to show with their item cards.</summary>
/// <param name="Items">The visible recommended items, in rank order.</param>
/// <param name="Images">Images of the items and their series.</param>
public sealed record SimilarItems(IReadOnlyList<BrowseItem> Items, IReadOnlyList<ItemImage> Images);
