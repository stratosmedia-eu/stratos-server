// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Paging;

/// <summary>
/// One page of a collection, with the totals a client needs to build paging controls.
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <param name="Items">The items on this page, in the requested sort order.</param>
/// <param name="Page">The page number, starting at 1.</param>
/// <param name="PageSize">The page size that was requested. The last page may hold fewer items.</param>
/// <param name="TotalItems">The number of items in the whole collection, after filtering.</param>
/// <param name="TotalPages">The number of pages in the whole collection. Zero when it is empty.</param>
/// <remarks>
/// Build it with <see cref="PagedResult.Create{T}(IReadOnlyList{T}, PageRequest, int)"/>, which
/// calculates <see cref="TotalPages"/>.
/// </remarks>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);

/// <summary>Creates <see cref="PagedResult{T}"/> values.</summary>
public static class PagedResult
{
    /// <summary>Creates a page and calculates its total page count.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items on this page.</param>
    /// <param name="request">The page that was requested. It must be valid.</param>
    /// <param name="totalItems">The number of items in the whole collection, after filtering.</param>
    /// <returns>The page, with <see cref="PagedResult{T}.TotalPages"/> filled in.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="request"/> is not valid (see <see cref="PageRequest.IsValid"/>).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="totalItems"/> is negative.
    /// </exception>
    public static PagedResult<T> Create<T>(IReadOnlyList<T> items, PageRequest request, int totalItems)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(totalItems);
        if (!request.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(request));
        }

        var totalPages = (int)(((long)totalItems + request.PageSize - 1) / request.PageSize);
        return new PagedResult<T>(items, request.Page, request.PageSize, totalItems, totalPages);
    }
}
