// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>Fetches a store's signed catalog. The host does it through the SSRF guard; nothing in it is trusted yet.</summary>
public interface IStoreCatalogSource
{
    /// <summary>Fetches the catalog at a URL.</summary>
    /// <param name="url">The https URL of the catalog.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>The catalog as published, or <see cref="StoreErrors.StoreUnreachable"/> or <see cref="StoreErrors.CatalogInvalid"/>.</returns>
    Task<Result<SignedCatalogDto>> FetchAsync(Uri url, CancellationToken cancellationToken = default);
}
