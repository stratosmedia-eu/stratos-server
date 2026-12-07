// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One package of a third-party store, as the Third-party stores tab lists it (ORB-03).</summary>
/// <param name="Package">The package.</param>
/// <param name="Store">The store it comes from, whose name is shown with it.</param>
/// <param name="IsUnverified">Always <c>true</c>: Stratos has not reviewed it (D-05). Shown as "Unverified".</param>
/// <param name="RunsOutOfProcess">Always <c>true</c>: a third-party plugin never runs in the server process (D-03).</param>
public sealed record ThirdPartyPackageDto(PackageListingDto Package, PackageStoreDto Store, bool IsUnverified = true, bool RunsOutOfProcess = true);
