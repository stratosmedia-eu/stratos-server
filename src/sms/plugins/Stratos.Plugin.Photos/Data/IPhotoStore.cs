// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Photos.Model;

namespace Stratos.Plugin.Photos.Data;

/// <summary>The photos plugin's table: each photo's details (PHOTO-01).</summary>
public interface IPhotoStore
{
    /// <summary>Stores a photo's details; its item must exist.</summary>
    /// <param name="photo">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    Task SavePhotoAsync(PhotoDetails photo, CancellationToken cancellationToken = default);

    /// <summary>Gets a photo's details.</summary>
    /// <param name="photoId">The photo's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c>.</returns>
    Task<PhotoDetails?> GetPhotoAsync(Guid photoId, CancellationToken cancellationToken = default);
}
