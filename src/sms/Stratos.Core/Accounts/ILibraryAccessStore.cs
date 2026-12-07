// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Accounts;

/// <summary>Keeps the libraries an account may see when it does not see all of them (<see cref="Account.HasAllLibraries"/>).</summary>
public interface ILibraryAccessStore
{
    /// <summary>Gets the libraries chosen for an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The library identifiers, in no particular order; empty when none were chosen.</returns>
    Task<IReadOnlyList<Guid>> GetLibraryIdsAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the libraries chosen for an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="libraryIds">The libraries; they must exist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the list is stored.</returns>
    Task ReplaceAsync(Guid accountId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default);
}
