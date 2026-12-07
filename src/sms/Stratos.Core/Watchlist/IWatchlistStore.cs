// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Watchlist;

/// <summary>Stores the items each profile has put on its list (PROG-06). Both database providers implement it.</summary>
public interface IWatchlistStore
{
    /// <summary>Puts an item on a profile's list. An item already on it keeps its first time.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="addedAt">When it is added.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the item is on the list.</returns>
    Task AddAsync(Guid profileId, Guid itemId, DateTimeOffset addedAt, CancellationToken cancellationToken = default);

    /// <summary>Takes an item off a profile's list.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was on the list.</returns>
    Task<bool> RemoveAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Tells which of the given items are on a profile's list.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The items on the list.</returns>
    Task<IReadOnlySet<Guid>> ContainsAsync(Guid profileId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Lists a profile's list, newest first, through the visibility filter (D-13): only items the profile may see.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="offset">How many to skip.</param>
    /// <param name="limit">How many at most.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The item ids of the page, and how many items are on the list in all.</returns>
    Task<(IReadOnlyList<Guid> ItemIds, int Total)> ListAsync(Guid profileId, int offset, int limit, CancellationToken cancellationToken = default);
}
