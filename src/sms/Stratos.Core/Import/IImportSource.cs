// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Import;

/// <summary>
/// Another media server whose libraries, watch history and naming Stratos can import (Plex, Jellyfin; SEAMS-01).
/// </summary>
/// <remarks>A seam without an implementation yet: the import card (MIG-01) may still change its shape.</remarks>
public interface IImportSource
{
    /// <summary>Gets the source's stable identifier, for example <c>jellyfin</c>.</summary>
    string SourceId { get; }

    /// <summary>Gets the name shown to the admin.</summary>
    string DisplayName { get; }

    /// <summary>Checks whether the source can read from a location the admin named.</summary>
    /// <param name="location">The source server's address or data folder.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the location holds data this source understands.</returns>
    Task<bool> CanImportAsync(string location, CancellationToken cancellationToken = default);
}
