// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Playback;

/// <summary>Loads and saves <see cref="PlaybackState"/> aggregates. Write side only.</summary>
public interface IPlaybackStateRepository
{
    /// <summary>Loads a profile's state for one item.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The state, or <c>null</c> when the profile has none for this item.</returns>
    Task<PlaybackState?> GetAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default);

    /// <summary>Stores a state, replacing the profile's earlier state for the same item.</summary>
    /// <param name="state">The state to store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the state is stored.</returns>
    Task SaveAsync(PlaybackState state, CancellationToken cancellationToken = default);

    /// <summary>Updates only the supplied position, played flag and last-played time in one write.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="positionMs">The new position, or <see langword="null"/> to keep it.</param>
    /// <param name="isPlayed">The new played flag, or <see langword="null"/> to keep it.</param>
    /// <param name="lastPlayedAt">The new last-played time, or <see langword="null"/> to keep it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the change is stored.</returns>
    Task UpdateAsync(Guid profileId, Guid mediaItemId, long? positionMs, bool? isPlayed, DateTimeOffset? lastPlayedAt, CancellationToken cancellationToken = default);

    /// <summary>Deletes a profile's state for one item.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a state was deleted; <c>false</c> when there was none.</returns>
    Task<bool> DeleteAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hides an item from the profile's "Continue watching" row, or shows it again. The profile's position and played mark stay.
    /// A hidden item comes back by itself when the profile plays it again, because its last-played time is then after the hide.
    /// </summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <param name="hiddenAt">When the item is hidden, or <see langword="null"/> to show it again.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the change is stored. A profile with no state for the item gets an empty one.</returns>
    Task SetHiddenAsync(Guid profileId, Guid mediaItemId, DateTimeOffset? hiddenAt, CancellationToken cancellationToken = default);

    /// <summary>Marks a finished playback and counts the transition to played once, even if clients repeat the report.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="completedAt">When the report reached the played threshold.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the played state and counter are stored.</returns>
    Task CompleteAsync(Guid profileId, Guid mediaItemId, DateTimeOffset completedAt, CancellationToken cancellationToken = default);
}
