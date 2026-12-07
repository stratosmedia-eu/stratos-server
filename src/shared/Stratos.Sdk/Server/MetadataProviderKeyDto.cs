// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The key settings of an outside metadata provider as the admin app shows them. The key itself is never returned (D-25).
/// </summary>
/// <param name="Enabled">Whether the provider has a key and is contacted.</param>
/// <param name="HasApiKey">Whether a key is set, from either source.</param>
/// <param name="Source">Where the key in use comes from: <c>settings</c> (entered in the admin app) or <c>configuration</c>; omitted without a key.</param>
public sealed record MetadataProviderKeyDto(bool Enabled, bool HasApiKey, string? Source = null);
