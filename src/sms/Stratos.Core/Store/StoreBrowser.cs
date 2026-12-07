// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Server;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>
/// The read side of Orbit (ORB-03, D-05): the Official tab and the Third-party stores tab, each in its own shape and
/// never mixed in one list. Every listing knows its store; installed versions and updates count only for packages
/// installed from that same store.
/// </summary>
/// <param name="stores">The third-party stores.</param>
/// <param name="source">Fetches catalogs.</param>
/// <param name="verifier">Checks catalogs.</param>
/// <param name="installed">What is installed, with each package's store of origin.</param>
/// <param name="server">This server's version, for the minimum server version of a package.</param>
/// <param name="settings">Where the official catalog is.</param>
public sealed class StoreBrowser(
    IPackageStoreRepository stores,
    IStoreCatalogSource source,
    CatalogVerifier verifier,
    IInstalledPackageQueries installed,
    IServerDescription server,
    StoreSettings settings)
{
    private static readonly PackageStoreDto _official = new(PackageStores.OfficialId, PackageStores.OfficialName, IsOfficial: true);

    /// <summary>Lists the Official tab.</summary>
    /// <param name="filter">The tab's filters.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>
    /// The official packages; empty while no official key is pinned (nothing could be verified, so nothing is fetched)
    /// or when the official catalog cannot be fetched or verified.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is <c>null</c>.</exception>
    public async Task<OfficialPackagesDto> ListOfficialAsync(PackageFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (OfficialCatalogKeys.Pinned.Count == 0)
        {
            return new OfficialPackagesDto(_official, []);
        }

        var index = await FetchVerifiedAsync(settings.OfficialCatalogUrl, OfficialCatalogKeys.Pinned, cancellationToken).ConfigureAwait(false);
        var all = await installed.ListAsync(cancellationToken).ConfigureAwait(false);
        return new OfficialPackagesDto(_official, index is null ? [] : Listings(index, PackageStores.OfficialId, all, server.Version, filter));
    }

    /// <summary>Lists the Third-party stores tab: every third-party store, or one.</summary>
    /// <param name="storeId">One store to list, or <c>null</c> for all of them.</param>
    /// <param name="filter">The tab's filters.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The packages, each with its store and marked unverified, and the stores that could not be read this time.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is <c>null</c>.</exception>
    public async Task<ThirdPartyPackagesDto> ListThirdPartyAsync(Guid? storeId, PackageFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var all = await installed.ListAsync(cancellationToken).ConfigureAwait(false);
        var packages = new List<ThirdPartyPackageDto>();
        var unreachable = new List<PackageStoreDto>();
        foreach (var store in await stores.ListThirdPartyAsync(cancellationToken).ConfigureAwait(false))
        {
            if (storeId is { } only && store.Id != only)
            {
                continue;
            }

            var dto = new PackageStoreDto(store.Id, store.Name, IsOfficial: false);
            var index = await FetchVerifiedAsync(store.Url, store.Keys, cancellationToken).ConfigureAwait(false);
            if (index is null)
            {
                unreachable.Add(dto);
                continue;
            }

            packages.AddRange(Listings(index, store.Id, all, server.Version, filter).Select(listing => new ThirdPartyPackageDto(listing, dto)));
        }

        return new ThirdPartyPackagesDto(packages, unreachable);
    }

    /// <summary>
    /// Turns one store's verified catalog into its listings: per package the newest version this server can use, its
    /// installed version and update only when it was installed from this store, then the filters.
    /// </summary>
    /// <param name="index">The store's verified catalog.</param>
    /// <param name="storeId">The store.</param>
    /// <param name="installed">Everything installed, from any store.</param>
    /// <param name="serverVersion">This server's version.</param>
    /// <param name="filter">The tab's filters.</param>
    /// <returns>The listings, by name.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static IReadOnlyList<PackageListingDto> Listings(
        CatalogIndexDto index, Guid storeId, IReadOnlyCollection<InstalledPackage> installed, string serverVersion, PackageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(serverVersion);
        ArgumentNullException.ThrowIfNull(filter);
        return [.. index.Packages
            .Where(entry => SemanticVersion.Compare(entry.MinServerVersion, serverVersion) <= 0)
            .GroupBy(entry => (entry.Kind, entry.Id))
            .Select(group =>
            {
                var newest = group.Aggregate((best, next) => SemanticVersion.Compare(next.Version, best.Version) > 0 ? next : best);
                var own = installed.FirstOrDefault(package => package.StoreId == storeId && package.Kind == newest.Kind && package.Id == newest.Id);
                return new PackageListingDto(
                    newest.Id,
                    newest.Kind,
                    newest.Name,
                    newest.Version,
                    newest.MediaType,
                    newest.Category,
                    own?.Version,
                    own is not null && SemanticVersion.Compare(newest.Version, own.Version) > 0);
            })
            .Where(filter.Matches)
            .OrderBy(listing => listing.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(listing => listing.Id, StringComparer.Ordinal)];
    }

    private async Task<CatalogIndexDto?> FetchVerifiedAsync(Uri url, IReadOnlyCollection<CatalogKey> keys, CancellationToken cancellationToken)
    {
        var fetched = await source.FetchAsync(url, cancellationToken).ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return null;
        }

        var verified = verifier.Verify(fetched.Value, keys);
        return verified.IsSuccess ? verified.Value : null;
    }
}
