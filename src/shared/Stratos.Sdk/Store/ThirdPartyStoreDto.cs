// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>A third-party store the server admin added, as the store's settings list it (ORB-03).</summary>
/// <param name="Id">The store's identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Url">The URL of its <c>catalog.json</c>.</param>
/// <param name="AddedAt">When it was added (UTC).</param>
/// <param name="KeyIds">The key IDs the server trusts for it: those that signed its catalog when it was added.</param>
public sealed record ThirdPartyStoreDto(Guid Id, string Name, string Url, DateTimeOffset AddedAt, IReadOnlyList<string> KeyIds);
