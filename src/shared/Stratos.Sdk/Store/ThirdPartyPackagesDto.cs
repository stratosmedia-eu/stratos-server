// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>
/// The Third-party stores tab of Orbit (<c>GET /api/v1/store/third-party/packages</c>). Its own shape, never mixed with
/// the Official tab (D-05).
/// </summary>
/// <param name="Packages">The packages of the third-party stores after the filters, each with its store.</param>
/// <param name="UnreachableStores">The stores whose catalog could not be fetched or verified this time.</param>
public sealed record ThirdPartyPackagesDto(IReadOnlyList<ThirdPartyPackageDto> Packages, IReadOnlyList<PackageStoreDto> UnreachableStores);
