// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>A third-party store the server admin added by URL (ORB-03, D-05). Its packages are always unverified.</summary>
/// <param name="Id">The store's identifier.</param>
/// <param name="Name">The name shown with its packages.</param>
/// <param name="Url">The https URL of its catalog.</param>
/// <param name="AddedAt">When it was added.</param>
/// <param name="Keys">The keys that signed its catalog when it was added; later catalogs must be signed by one of them.</param>
public sealed record ThirdPartyStore(Guid Id, string Name, Uri Url, DateTimeOffset AddedAt, IReadOnlyList<CatalogKey> Keys);
