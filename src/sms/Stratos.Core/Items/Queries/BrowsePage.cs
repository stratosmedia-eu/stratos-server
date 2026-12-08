// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Queries;

/// <summary>One slice of a browse query and the size of the whole answer.</summary>
/// <param name="Items">The items of the slice.</param>
/// <param name="TotalCount">How many items match, before <see cref="BrowseQuery.StartIndex"/> and <see cref="BrowseQuery.Limit"/> apply, or zero when the caller skips the count.</param>
public sealed record BrowsePage(IReadOnlyList<BrowseItem> Items, int TotalCount);
