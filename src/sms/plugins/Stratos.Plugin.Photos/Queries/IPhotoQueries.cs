// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Photos;

namespace Stratos.Plugin.Photos.Queries;

/// <summary>
/// The reads of the photos API (PHOTO-01.2). Every read takes the libraries the profile may see, which the endpoint gets
/// from the visibility filter (D-13); a photo outside them is never returned.
/// </summary>
public interface IPhotoQueries
{
    /// <summary>Gets a page of the timeline: the photos of the given libraries, newest first, undated last.</summary>
    /// <param name="libraryIds">The photo libraries the profile may see.</param>
    /// <param name="offset">How many to skip.</param>
    /// <param name="limit">The most to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page and the total.</returns>
    Task<(IReadOnlyList<PhotoDto> Items, int Total)> ListTimelineAsync(IReadOnlyCollection<Guid> libraryIds, int offset, int limit, CancellationToken cancellationToken = default);

    /// <summary>Gets the albums of the given libraries, the one with the newest photo first.</summary>
    /// <param name="libraryIds">The photo libraries the profile may see.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The albums.</returns>
    Task<IReadOnlyList<PhotoAlbumDto>> ListAlbumsAsync(IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);
}
