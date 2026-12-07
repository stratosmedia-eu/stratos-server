// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>A store of Orbit that packages come from: the official catalog or a third-party store (DECISIONS.md D-05).</summary>
/// <param name="Id">The store's identifier.</param>
/// <param name="Name">The store's name, shown wherever one of its packages appears (list, detail, updates, settings).</param>
/// <param name="IsOfficial">
/// <c>true</c> for the signed Stratos catalog; <c>false</c> for a third-party store, whose packages show as unverified.
/// </param>
public sealed record PackageStoreDto(Guid Id, string Name, bool IsOfficial);
