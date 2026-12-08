// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Collections;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Collections.Queries;

/// <summary>
/// The read side of collections (COLL-01): what a profile sees, through the visibility filter (DECISIONS.md D-13).
/// </summary>
/// <remarks>
/// A profile sees its own collections and the server collections that hold at least one title it may see; a server admin
/// also sees the server collections it may see none of, so that it can manage them. Counts and members are always only
/// the titles the profile may see. Another profile's collection never exists for it.
/// </remarks>
public interface ICollectionQueries
{
    /// <summary>Lists the collections a profile sees, by sort name, each with its own picture when it has one (one query, no lookup per collection).</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="isServerAdmin">Whether the profile manages the server.</param>
    /// <param name="page">The page. It must be valid (<see cref="PageRequest.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The page and the total number of collections the profile sees.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="page"/> is out of range.</exception>
    Task<PagedResult<CollectionDto>> ListAsync(Guid profileId, bool isServerAdmin, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Lists a slice of the collections the profile sees, by sort name.</summary>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="isServerAdmin">Whether the profile manages the server.</param>
    /// <param name="offset">The number of collections to skip.</param>
    /// <param name="limit">The maximum number to return.</param>
    /// <param name="includeTotalCount">Whether to count every matching collection.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The visible slice and the total, or zero when the count is omitted.</returns>
    Task<(IReadOnlyList<CollectionDto> Items, int TotalCount)> ListAsync(
        Guid profileId, bool isServerAdmin, long offset, int limit, bool includeTotalCount, CancellationToken cancellationToken = default);

    /// <summary>Gets one collection as the profile sees it.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="isServerAdmin">Whether the profile manages the server.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The collection, or <c>null</c> when it does not exist for the profile.</returns>
    Task<CollectionDto?> GetAsync(Guid id, Guid profileId, bool isServerAdmin, CancellationToken cancellationToken = default);

    /// <summary>Lists the visible collections that include an item, using its series for an episode.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The collection summaries, or <c>null</c> for a missing or hidden requested item.</returns>
    Task<IReadOnlyList<CollectionDto>?> ListContainingItemAsync(Guid itemId, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the titles of a collection the profile may see, in the collection's order: by hand (position), or by release
    /// (year, unknown years last, then title).
    /// </summary>
    /// <param name="id">The collection.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The item identifiers in order; empty for a collection that does not exist.</returns>
    Task<IReadOnlyList<Guid>> ListItemIdsAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default);
}
