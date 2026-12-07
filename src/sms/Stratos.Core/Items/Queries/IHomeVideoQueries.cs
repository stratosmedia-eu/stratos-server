// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.HomeVideos;

namespace Stratos.Core.Items.Queries;

/// <summary>
/// Reads the home videos a profile may see (HOMEVID), grouped by folder and sorted by when they were recorded. Goes
/// through the visibility filter like every item query (D-13): another account sees nothing of a private library.
/// </summary>
public interface IHomeVideoQueries
{
    /// <summary>The most home videos one call returns.</summary>
    const int MaxVideos = 10_000;

    /// <summary>Lists the home videos of the home-video libraries a profile may see.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="libraryId">Only this library, or <c>null</c> for all of them.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The folders, the one with the oldest video first; videos oldest first within each. At most <see cref="MaxVideos"/> videos.</returns>
    Task<IReadOnlyList<HomeVideoFolderDto>> ListAsync(Guid profileId, Guid? libraryId, CancellationToken cancellationToken = default);
}
