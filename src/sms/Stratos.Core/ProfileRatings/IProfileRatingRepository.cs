// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.ProfileRatings;

/// <summary>Stores the ratings profiles give items (VID-08.5a). Both database providers implement it.</summary>
public interface IProfileRatingRepository
{
    /// <summary>Stores a profile's rating of an item, replacing an earlier one.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <param name="halves">The stored value, 1 to 10 (half stars).</param>
    /// <param name="ratedAt">When the rating is made.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the rating is stored.</returns>
    Task SetAsync(Guid profileId, Guid mediaItemId, int halves, DateTimeOffset ratedAt, CancellationToken cancellationToken = default);

    /// <summary>Gets a profile's rating of an item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored value (1 to 10), or <c>null</c> when the profile has not rated the item.</returns>
    Task<int?> GetAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default);

    /// <summary>Removes a profile's rating of an item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a rating was removed; <c>false</c> when there was none.</returns>
    Task<bool> RemoveAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default);
}
