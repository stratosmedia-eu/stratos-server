// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Core.Favorites;

/// <summary>Marks an item as a favourite of a profile, or takes the mark away, because the profile says so (GAPS #92).</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="favorites">Stores the mark.</param>
/// <param name="time">The clock.</param>
public sealed class SetFavoriteHandler(IContentAccessPolicy access, IMediaItemRepository items, IFavoriteRepository favorites, TimeProvider time)
{
    /// <summary>Marks the item as a favourite.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when the item already was a favourite), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> AddAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await favorites.AddAsync(profileId, itemId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Takes the favourite mark away.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when the item was not a favourite), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> RemoveAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await favorites.RemoveAsync(profileId, itemId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<bool> ExistsAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken) =>
        await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
        && await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not null;
}
