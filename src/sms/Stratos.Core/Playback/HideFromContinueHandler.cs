// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Core.Playback;

/// <summary>Hides an item from a profile's "Continue watching" row and shows it again (CAPI-13).</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="states">Stores the state.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The position stays, so the item is still resumable from its own page. It returns to the row on its own when the profile
/// plays it again (its last-played time is then after the hide).
/// </remarks>
public sealed class HideFromContinueHandler(IContentAccessPolicy access, IMediaItemRepository items, IPlaybackStateRepository states, TimeProvider time)
{
    /// <summary>Hides the item from the profile's "Continue watching" row.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when it was hidden already), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<Result> HideAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default) =>
        SetAsync(profileId, itemId, time.GetUtcNow(), cancellationToken);

    /// <summary>Shows the item in the profile's "Continue watching" row again.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when it was not hidden), or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<Result> UnhideAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default) =>
        SetAsync(profileId, itemId, null, cancellationToken);

    private async Task<Result> SetAsync(Guid profileId, Guid itemId, DateTimeOffset? hiddenAt, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
            || await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is null)
        {
            return MediaItemErrors.NotFound(itemId);
        }

        // Nothing to unhide for a profile that never played the item: do not create a row for it.
        if (hiddenAt is null && await states.GetAsync(profileId, itemId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result.Success();
        }

        await states.SetHiddenAsync(profileId, itemId, hiddenAt, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
