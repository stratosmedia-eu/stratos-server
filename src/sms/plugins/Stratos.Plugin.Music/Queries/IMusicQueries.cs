// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Music;
using Stratos.Sdk.Music;

namespace Stratos.Plugin.Music.Queries;

/// <summary>
/// The reads of the music API (MUS-07): SQL shaped for the screens, straight to the SDK's DTOs. Every read takes the
/// music libraries the profile may see and returns nothing outside them (D-13).
/// </summary>
public interface IMusicQueries
{
    /// <summary>Lists artists.</summary>
    /// <param name="query">The page and filters.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The artists by sort name, and how many there are in all.</returns>
    Task<(IReadOnlyList<ArtistDto> Items, int Total)> ListArtistsAsync(ArtistQuery query, CancellationToken cancellationToken = default);

    /// <summary>Gets an artist.</summary>
    /// <param name="artistId">The artist.</param>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The artist, or <c>null</c> when there is none the profile may see.</returns>
    Task<ArtistDto?> GetArtistAsync(Guid artistId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);

    /// <summary>Lists albums.</summary>
    /// <param name="query">The page, filters, and order.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The albums, and how many there are in all.</returns>
    Task<(IReadOnlyList<AlbumDto> Items, int Total)> ListAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken = default);

    /// <summary>Gets an album with its discs and tracks.</summary>
    /// <param name="albumId">The album.</param>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The album, or <c>null</c> when there is none the profile may see.</returns>
    Task<AlbumDetailDto?> GetAlbumAsync(Guid albumId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);

    /// <summary>Gets tracks by ID, in the order asked; tracks that are gone or not visible are left out.</summary>
    /// <param name="trackIds">The tracks, in order; repeats are kept (a playlist may hold a track twice).</param>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The tracks.</returns>
    Task<IReadOnlyList<TrackDto>> GetTracksAsync(IReadOnlyList<Guid> trackIds, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);

    /// <summary>Lists the genres of the albums, with how many albums have each.</summary>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The genres by name (case does not split a genre).</returns>
    Task<IReadOnlyList<GenreDto>> ListGenresAsync(IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);

    /// <summary>Lists the tracks a profile played last, newest first.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="limit">How many at most.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The tracks.</returns>
    Task<IReadOnlyList<TrackDto>> ListRecentlyPlayedAsync(Guid profileId, IReadOnlyCollection<Guid> libraryIds, int limit, CancellationToken cancellationToken = default);

    /// <summary>Lists a profile's playlists, or gets one.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="playlistId">One playlist, or <c>null</c> for all of them.</param>
    /// <param name="libraryIds">The libraries the profile may see; the counts and durations include only their tracks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The playlists by name.</returns>
    Task<IReadOnlyList<PlaylistDto>> ListPlaylistsAsync(Guid profileId, Guid? playlistId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);
}
