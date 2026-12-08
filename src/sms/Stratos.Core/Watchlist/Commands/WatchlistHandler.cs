// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Watchlist.Commands;

/// <summary>Puts items on a profile's list and takes them off, and lists the list (PROG-06).</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="store">Stores the list.</param>
/// <param name="time">The clock.</param>
public sealed class WatchlistHandler(IContentAccessPolicy access, IMediaItemRepository items, IWatchlistStore store, TimeProvider time)
{
    /// <summary>Puts an item on the profile's list.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when the item already was on the list), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> AddAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await store.AddAsync(profileId, itemId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Takes an item off the profile's list.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when it was not on the list), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> RemoveAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await ExistsAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await store.RemoveAsync(profileId, itemId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Lists the profile's list, newest first, through the visibility filter (D-13).</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="offset">How many to skip.</param>
    /// <param name="limit">How many at most.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The item ids of the page, and the total.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<(IReadOnlyList<Guid> ItemIds, int Total)> ListAsync(Guid profileId, int offset, int limit, CancellationToken cancellationToken = default) =>
        store.ListAsync(profileId, offset, limit, cancellationToken);

    /// <summary>Tells which of the items are on the profile's list.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The items on the list.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<IReadOnlySet<Guid>> ContainsAsync(Guid profileId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default) =>
        store.ContainsAsync(profileId, itemIds, cancellationToken);

    private async Task<bool> ExistsAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken) =>
        await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
        && await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is { Kind: var kind }
        && kind != ItemKind.MoviePart;
}
