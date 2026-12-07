// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>
/// Adds a third-party store by URL (ORB-03, D-05): only after the admin accepted the "unofficial, not reviewed"
/// warning, and only when the store's catalog is signed. The keys that signed it are the ones trusted from then on.
/// </summary>
/// <param name="stores">Where the store is kept.</param>
/// <param name="source">Fetches the catalog.</param>
/// <param name="verifier">Checks the catalog.</param>
/// <param name="ids">Makes the store's identifier.</param>
/// <param name="time">The clock.</param>
public sealed class AddThirdPartyStoreHandler(
    IPackageStoreRepository stores, IStoreCatalogSource source, CatalogVerifier verifier, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Adds the store.</summary>
    /// <param name="request">The URL, the accepted warning, and an optional name.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The new store, or <see cref="StoreErrors.WarningNotAccepted"/>, <see cref="StoreErrors.UrlInvalid"/>,
    /// <see cref="StoreErrors.NameInvalid"/>, an error of <see cref="IStoreCatalogSource.FetchAsync"/>,
    /// <see cref="StoreErrors.CatalogSignatureInvalid"/> when the catalog carries no usable key or signature, an error of
    /// <see cref="CatalogVerifier.Verify"/>, or <see cref="StoreErrors.UrlTaken"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<ThirdPartyStore>> HandleAsync(AddThirdPartyStoreRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.AcceptUnverified)
        {
            return StoreErrors.WarningNotAccepted;
        }

        if (StoreUrls.Parse(request.Url) is not { } url)
        {
            return StoreErrors.UrlInvalid;
        }

        var name = (request.Name ?? url.Host).Trim();
        if (!PackageRules.IsDisplayText(name, PackageRules.MaxNameLength))
        {
            return StoreErrors.NameInvalid;
        }

        var fetched = await source.FetchAsync(url, cancellationToken).ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return fetched.Error;
        }

        if (KeysOf(fetched.Value) is not { Count: > 0 } keys)
        {
            return StoreErrors.CatalogSignatureInvalid;
        }

        var verified = verifier.Verify(fetched.Value, keys);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var store = new ThirdPartyStore(ids.NewId(), name, url, time.GetUtcNow(), keys);
        var added = await stores.AddThirdPartyAsync(store, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error : store;
    }

    // The keys a catalog names, each checked against its key ID; one malformed key and none is trusted.
    private static IReadOnlyList<CatalogKey>? KeysOf(SignedCatalogDto catalog)
    {
        var keys = new List<CatalogKey>();
        foreach (var signature in catalog.Signatures ?? [])
        {
            if (signature?.PublicKey is not { } text)
            {
                return null;
            }

            byte[] raw;
            try
            {
                raw = Base64Url.DecodeFromChars(text);
            }
            catch (FormatException)
            {
                return null;
            }

            if (raw.Length != CatalogKey.PublicKeyLength || CatalogKey.IdOf(raw) != signature.KeyId)
            {
                return null;
            }

            keys.Add(new CatalogKey(raw));
        }

        return [.. keys.DistinctBy(key => key.KeyId)];
    }
}
