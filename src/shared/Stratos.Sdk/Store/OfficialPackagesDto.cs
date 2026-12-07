// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>
/// The Official tab of Orbit (<c>GET /api/v1/store/official/packages</c>): the signed Stratos catalog only. It has its own
/// shape so that it can never hold a third-party package (D-05).
/// </summary>
/// <param name="Store">The official store.</param>
/// <param name="Packages">Its packages after the filters.</param>
public sealed record OfficialPackagesDto(PackageStoreDto Store, IReadOnlyList<PackageListingDto> Packages);
