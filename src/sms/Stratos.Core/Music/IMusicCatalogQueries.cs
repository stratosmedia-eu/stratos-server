// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Music;

namespace Stratos.Core.Music;

/// <summary>
/// The narrow read-only view of the music catalog that other server code (the Jellyfin-compatible API, JFC-03d) may use.
/// The music plugin implements it; the caller depends on this interface only, never on the plugin (plugins reference no
/// other plugin). Every read takes the music libraries the profile may see and returns nothing outside them (D-13).
/// </summary>
public interface IMusicCatalogQueries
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
    /// <param name="trackIds">The tracks, in order; repeats are kept.</param>
    /// <param name="libraryIds">The libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The tracks.</returns>
    Task<IReadOnlyList<TrackDto>> GetTracksAsync(IReadOnlyList<Guid> trackIds, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);
}
