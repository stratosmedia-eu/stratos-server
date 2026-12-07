// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Core.ProfileRatings;

/// <summary>Sets or removes the profile's own rating of an item (VID-08.5a). Every profile, kids included, rates for itself only.</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="ratings">Stores the rating.</param>
/// <param name="time">The clock.</param>
public sealed class SetProfileRatingHandler(IContentAccessPolicy access, IMediaItemRepository items, IProfileRatingRepository ratings, TimeProvider time)
{
    /// <summary>Stores the rating, replacing the profile's earlier one.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="stars">The stars: 0.5 to 5.0 in half steps.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, <see cref="ProfileRatingErrors.StarsInvalid"/> for stars off the scale, or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> SetAsync(Guid profileId, Guid itemId, double stars, CancellationToken cancellationToken = default)
    {
        if (!ProfileRatingStars.TryToHalves(stars, out var halves))
        {
            return ProfileRatingErrors.StarsInvalid;
        }

        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await ratings.SetAsync(profileId, itemId, halves, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Removes the profile's rating of the item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when there was no rating), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> RemoveAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await ratings.RemoveAsync(profileId, itemId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<bool> ExistsAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken) =>
        await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
        && await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not null;
}
