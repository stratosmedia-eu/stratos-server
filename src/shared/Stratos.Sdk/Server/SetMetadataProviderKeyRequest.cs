// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>Request to set the key of an outside metadata provider. The server checks it with one call to the provider before it stores it.</summary>
/// <param name="ApiKey">The key; for TMDb the API Read Access Token.</param>
public sealed record SetMetadataProviderKeyRequest(string ApiKey);
