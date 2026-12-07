// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>A package installed on this server, with the store it came from (its store of origin, D-05).</summary>
/// <param name="Kind">Plugin or app.</param>
/// <param name="Id">The package's identifier.</param>
/// <param name="Version">The installed version.</param>
/// <param name="StoreId">The store it was installed from; it is updated from that store only.</param>
public sealed record InstalledPackage(PackageKind Kind, string Id, string Version, Guid StoreId);
