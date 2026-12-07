// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Data;

/// <summary>The profiles' playlists and play queues (MUS-07).</summary>
public interface IPlaylistStore
{
    /// <summary>Gets a playlist with all its stored tracks (visible or not; reads filter them).</summary>
    /// <param name="playlistId">The playlist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The playlist, or <c>null</c> when there is none.</returns>
    Task<Playlist?> GetPlaylistAsync(Guid playlistId, CancellationToken cancellationToken = default);

    /// <summary>Stores a playlist, replacing its name and tracks.</summary>
    /// <param name="playlist">The playlist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task SavePlaylistAsync(Playlist playlist, CancellationToken cancellationToken = default);

    /// <summary>Deletes a playlist of a profile.</summary>
    /// <param name="playlistId">The playlist.</param>
    /// <param name="profileId">Its profile; another profile's playlist is not deleted.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was deleted.</returns>
    Task<bool> DeletePlaylistAsync(Guid playlistId, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Gets a profile's play queue.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The queue, or <c>null</c> when the profile never saved one.</returns>
    Task<PlayQueueState?> GetPlayQueueAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Stores a profile's play queue, replacing the one stored.</summary>
    /// <param name="queue">The queue.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task SavePlayQueueAsync(PlayQueueState queue, CancellationToken cancellationToken = default);
}
