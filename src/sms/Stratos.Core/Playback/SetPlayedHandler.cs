// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Core.Playback;

/// <summary>Marks an item played or not played for a profile, because the profile says so (PROG-01.3).</summary>
/// <param name="access">The visibility filter (D-13).</param>
/// <param name="items">Reads the item.</param>
/// <param name="states">Stores the state.</param>
/// <param name="gate">Lets the next progress report write at once.</param>
/// <param name="time">The clock.</param>
public sealed class SetPlayedHandler(IContentAccessPolicy access, IMediaItemRepository items, IPlaybackStateRepository states, ProgressWriteGate gate, TimeProvider time)
{
    /// <summary>Marks the item as played; its position is forgotten.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="MediaItemErrors.NotFound(Guid)"/> when the item does not exist, has no file, or the profile may not see it.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> MarkPlayedAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await IsPlayableAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        var current = await states.GetAsync(profileId, itemId, cancellationToken).ConfigureAwait(false) ?? PlaybackState.Create(profileId, itemId).Value;
        await states.SaveAsync(current.MarkPlayed(time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        gate.TryWrite(profileId, itemId, mustWrite: true);
        return Result.Success();
    }

    /// <summary>Marks the item as not played; its position is forgotten.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when the profile had nothing for the item), or <see cref="MediaItemErrors.NotFound(Guid)"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> MarkUnplayedAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!await IsPlayableAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        if (await states.GetAsync(profileId, itemId, cancellationToken).ConfigureAwait(false) is { } current)
        {
            await states.SaveAsync(current.MarkUnplayed(), cancellationToken).ConfigureAwait(false);
        }

        gate.TryWrite(profileId, itemId, mustWrite: true);
        return Result.Success();
    }

    /// <summary>Sets the supplied playback state fields directly, keeping any field the caller omits.</summary>
    /// <remarks>Use for an explicit edit of the saved state. Playback reports apply thresholds and count viewing activity.</remarks>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="positionMs">The exact position in milliseconds, if supplied.</param>
    /// <param name="isPlayed">The played flag, if supplied.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, an invalid position, or not found when the item is missing, unplayable or invisible.</returns>
    public async Task<Result> UpdateAsync(Guid profileId, Guid itemId, long? positionMs, bool? isPlayed, CancellationToken cancellationToken = default)
    {
        if (positionMs is < 0)
        {
            return PlaybackStateErrors.PositionInvalid;
        }

        if (!await IsPlayableAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return MediaItemErrors.NotFound(itemId);
        }

        if (positionMs is not null || isPlayed is not null)
        {
            var lastPlayedAt = positionMs is not null || isPlayed == true ? time.GetUtcNow() : (DateTimeOffset?)null;
            await states.UpdateAsync(profileId, itemId, positionMs, isPlayed, lastPlayedAt, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private async Task<bool> IsPlayableAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken) =>
        await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)
        && await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is { Path: not null };
}
