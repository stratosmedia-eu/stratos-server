// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Libraries;

/// <summary>
/// Keeps who a home-video library is shared with (HOMEVID): the accounts besides its owner whose profiles may see it.
/// The visibility filter reads the same rows; for a home-video library nothing else grants access.
/// </summary>
public interface ILibraryShareStore
{
    /// <summary>Gets the accounts a library is shared with.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The accounts' IDs; empty for a private library or one that does not exist.</returns>
    Task<IReadOnlyList<Guid>> GetAccountIdsAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the accounts a library is shared with.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="accountIds">The accounts; every one must exist. Empty makes the library private again.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the shares are stored.</returns>
    Task ReplaceAsync(Guid libraryId, IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken = default);
}
