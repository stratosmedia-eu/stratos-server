// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Items.Queries;

/// <summary>
/// The read side of items: returns the API's read models directly, without loading
/// <see cref="MediaItem"/> entities (code-style.md, light CQRS).
/// </summary>
/// <remarks>
/// Every method takes the profile that is asking. The implementation fills in that profile's progress
/// and returns only what the profile may see: the visibility filter (DECISIONS.md D-13) applies to
/// every query here, so a hidden item looks exactly like a missing one.
/// </remarks>
public interface IMediaItemQueries
{
    /// <summary>Lists the top-level items of a library, one page at a time, ordered by sort title.</summary>
    /// <param name="libraryId">The identifier of the library.</param>
    /// <param name="profileId">The identifier of the profile that is asking.</param>
    /// <param name="page">Which page to return. Must be valid (<see cref="PageRequest.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page. Empty when the library does not exist or the profile may not see it.</returns>
    Task<PagedResult<MediaItemSummaryDto>> ListByLibraryAsync(
        Guid libraryId,
        Guid profileId,
        PageRequest page,
        CancellationToken cancellationToken = default);

    /// <summary>Lists a slice of the same top-level library items, including collapsed collections when configured.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="offset">The number of entries to skip.</param>
    /// <param name="limit">The maximum number to return.</param>
    /// <param name="includeTotalCount">Whether to count every matching entry.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The visible slice and the total, or zero when the count is omitted.</returns>
    Task<(IReadOnlyList<MediaItemSummaryDto> Items, int TotalCount)> ListByLibraryAsync(
        Guid libraryId, Guid profileId, long offset, int limit, bool includeTotalCount, CancellationToken cancellationToken = default);

    /// <summary>Lists the items directly below an item (the seasons of a series, the episodes of a season).</summary>
    /// <param name="parentId">The identifier of the parent item.</param>
    /// <param name="profileId">The identifier of the profile that is asking.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The children the profile may see, ordered by sort title.</returns>
    Task<IReadOnlyList<MediaItemSummaryDto>> ListChildrenAsync(
        Guid parentId,
        Guid profileId,
        CancellationToken cancellationToken = default);

    /// <summary>Gets everything the detail page of one item shows.</summary>
    /// <param name="id">The identifier of the item.</param>
    /// <param name="profileId">The identifier of the profile that is asking.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The item, or <c>null</c> when it does not exist or the profile may not see it.</returns>
    Task<MediaItemDetailDto?> GetDetailAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Gets the summaries of items by identifier, for the live events <c>ItemAdded</c> and <c>ItemUpdated</c> (GAPS #55).</summary>
    /// <param name="ids">The identifiers of the items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The summaries of the items that exist, without any profile's progress, in no particular order.</returns>
    /// <remarks>
    /// This is the one method here that does <b>not</b> apply the visibility filter: one summary goes to a whole hub group, so
    /// the caller decides who receives it (the group of the item's library). It never carries a profile's <c>UserData</c>.
    /// </remarks>
    Task<IReadOnlyList<MediaItemSummaryDto>> GetSummariesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
}
