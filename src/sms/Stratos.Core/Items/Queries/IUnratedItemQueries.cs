// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Paging;

namespace Stratos.Core.Items.Queries;

/// <summary>Lists media items that do not have a normalized minimum age in any country.</summary>
public interface IUnratedItemQueries
{
    /// <summary>Lists items with no usable rating, ordered by title.</summary>
    /// <param name="page">The page to return.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The requested page and the total number of matching items.</returns>
    Task<PagedResult<UnratedItem>> ListAsync(PageRequest page, CancellationToken cancellationToken = default);
}
