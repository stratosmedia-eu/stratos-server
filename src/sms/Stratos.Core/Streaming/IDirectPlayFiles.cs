// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Streaming;

/// <summary>
/// Opens the original file of an item for direct play (STR-01), through the storage provider of its root (DECISIONS.md
/// D-11), for the native stream endpoint and the Jellyfin-compatible one alike.
/// </summary>
public interface IDirectPlayFiles
{
    /// <summary>Opens the file of an item for a profile.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="profileId">The profile that is watching; the visibility filter is applied for it (DECISIONS.md D-13).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The file; the caller disposes it. <see cref="Items.MediaItemErrors.NotFound(Guid)"/> when the item does not exist,
    /// the profile may not see it, it has no file (a series), the file is gone, or its path fails the path guard: a hidden
    /// file looks exactly like a missing one. <see cref="Storage.StorageErrors.Offline(string)"/> (or another error for which
    /// <see cref="Storage.StorageErrors.IsOffline(Results.Error)"/> is true) when the root cannot be reached.
    /// </returns>
    Task<Result<DirectPlayFile>> OpenAsync(Guid itemId, Guid profileId, CancellationToken cancellationToken = default);
}
