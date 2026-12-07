// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Store;

/// <summary>The third-party stores of this server (<c>package_stores</c> rows that are not official; ORB-03).</summary>
public interface IPackageStoreRepository
{
    /// <summary>Lists the third-party stores, by name.</summary>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The stores; empty on a new server, which has none.</returns>
    Task<IReadOnlyList<ThirdPartyStore>> ListThirdPartyAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets one third-party store.</summary>
    /// <param name="id">The store's identifier.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The store, or <c>null</c> when no third-party store has that identifier (the official one included).</returns>
    Task<ThirdPartyStore?> GetThirdPartyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Adds a third-party store.</summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="StoreErrors.UrlTaken"/> when a store with the same URL exists.</returns>
    Task<Result> AddThirdPartyAsync(ThirdPartyStore store, CancellationToken cancellationToken = default);

    /// <summary>Removes a third-party store.</summary>
    /// <param name="id">The store's identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success; <see cref="StoreErrors.StoreNotFound"/> (also for the official store, which cannot be removed); or
    /// <see cref="StoreErrors.StoreInUse"/> while a package installed from it is still installed.
    /// </returns>
    Task<Result> RemoveThirdPartyAsync(Guid id, CancellationToken cancellationToken = default);
}
