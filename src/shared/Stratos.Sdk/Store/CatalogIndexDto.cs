// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>A store's catalog: every package version it offers. The signed payload of a <see cref="SignedCatalogDto"/>.</summary>
/// <param name="FormatVersion">The version of this format; 1.</param>
/// <param name="GeneratedAt">When the store wrote it (UTC).</param>
/// <param name="ExpiresAt">
/// After this time the server no longer trusts the index (UTC), so an old index with a withdrawn package cannot be
/// replayed forever. A store publishes a fresh one before then.
/// </param>
/// <param name="Packages">The package versions.</param>
public sealed record CatalogIndexDto(int FormatVersion, DateTimeOffset GeneratedAt, DateTimeOffset ExpiresAt, IReadOnlyList<CatalogEntryDto> Packages);
