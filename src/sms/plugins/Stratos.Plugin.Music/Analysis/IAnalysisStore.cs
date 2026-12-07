// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Analysis;

/// <summary>Stores what the audio analysis jobs measured (MUS-04).</summary>
public interface IAnalysisStore
{
    /// <summary>Gets a track's analysis.</summary>
    /// <param name="trackId">The track.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The analysis, or <c>null</c> when the track was not analysed.</returns>
    Task<TrackAnalysis?> GetTrackAsync(Guid trackId, CancellationToken cancellationToken = default);

    /// <summary>Gets the analyses of several tracks.</summary>
    /// <param name="trackIds">The tracks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The analyses that exist.</returns>
    Task<IReadOnlyList<TrackAnalysis>> GetTracksAsync(IReadOnlyCollection<Guid> trackIds, CancellationToken cancellationToken = default);

    /// <summary>Saves a track's analysis, replacing an earlier one.</summary>
    /// <param name="analysis">The analysis.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task SaveTrackAsync(TrackAnalysis analysis, CancellationToken cancellationToken = default);

    /// <summary>Gets an album's loudness.</summary>
    /// <param name="albumId">The album.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The loudness, or <c>null</c> when it was not worked out.</returns>
    Task<AlbumLoudness?> GetAlbumAsync(Guid albumId, CancellationToken cancellationToken = default);

    /// <summary>Saves an album's loudness, replacing an earlier one.</summary>
    /// <param name="loudness">The loudness.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task SaveAlbumAsync(AlbumLoudness loudness, CancellationToken cancellationToken = default);
}
