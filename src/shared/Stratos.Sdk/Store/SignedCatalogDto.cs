// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>
/// The file a store publishes (<c>catalog.json</c>): the index as exact bytes, and signatures over those bytes. The bytes
/// are signed as they are, so no one has to agree on how JSON is written; several signatures carry a key change.
/// </summary>
/// <param name="Payload">The UTF-8 JSON of a <see cref="CatalogIndexDto"/>, base64url without padding.</param>
/// <param name="Signatures">The signatures over the decoded payload.</param>
public sealed record SignedCatalogDto(string Payload, IReadOnlyList<CatalogSignatureDto> Signatures);
