// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Progress;

namespace Stratos.Core.Playback;

/// <summary>Reads what a profile has done with one item: the query behind <c>GET /accounts/me/progress/{itemId}</c> (CONST-01.1).</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="states">Reads the state.</param>
public sealed class GetItemProgressHandler(IContentAccessPolicy access, IMediaItemRepository items, IPlaybackStateRepository states)
{
    /// <summary>Gets the profile's position, played state, and last play time for the item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The state (position 0, not played, no last play time when the profile never played it), or
    /// <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist, has no file, or the profile may not see it.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<UserItemDataDto>> HandleAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
            || await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { Path: not null } item)
        {
            return MediaItemErrors.NotFound(itemId);
        }

        if (item.Kind == ItemKind.MoviePart && item.ParentId is { } filmId)
        {
            if (!await access.CanSeeItemAsync(profileId, filmId, cancellationToken).ConfigureAwait(false))
            {
                return MediaItemErrors.NotFound(itemId);
            }

            itemId = filmId;
        }

        return await states.GetAsync(profileId, itemId, cancellationToken).ConfigureAwait(false) is { } state
            ? new UserItemDataDto(state.PositionMs, state.IsPlayed, state.LastPlayedAt)
            : new UserItemDataDto(0, false);
    }
}
