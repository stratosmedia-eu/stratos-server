// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Favorites;

/// <summary>Stores which items a profile has marked as favourites (GAPS #92). Write side only; lists read the mark through the item queries.</summary>
public interface IFavoriteRepository
{
    /// <summary>Marks an item as a favourite of a profile. Marking an item that already is one changes nothing.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="markedAt">When the mark is made; kept from the first mark when there already is one.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the mark is stored.</returns>
    Task AddAsync(Guid profileId, Guid mediaItemId, DateTimeOffset markedAt, CancellationToken cancellationToken = default);

    /// <summary>Removes a profile's favourite mark from an item.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a mark was removed; <c>false</c> when the item was not a favourite.</returns>
    Task<bool> RemoveAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default);
}
