// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One signature over a catalog's payload (Ed25519 today; <paramref name="Alg"/> names it, D-39).</summary>
/// <param name="KeyId">Which key signed: the first 16 hexadecimal digits of the SHA-256 of its raw public key.</param>
/// <param name="Signature">The 64-byte signature, base64url without padding.</param>
/// <param name="PublicKey">
/// The raw 32-byte public key, base64url, so a third-party store can be added by its URL alone: the server keeps the keys
/// it saw when the store was added and trusts only those afterwards (ORB-03). The official store's keys are pinned in
/// the server, and this field is ignored for it.
/// </param>
/// <param name="Alg">
/// The JOSE name of the signature algorithm, <c>EdDSA</c> for Ed25519 (PQ-04). Missing in catalogs signed before it was
/// added, which are Ed25519; a verifier refuses a signature by a trusted key under any algorithm it does not know.
/// </param>
public sealed record CatalogSignatureDto(string KeyId, string Signature, string? PublicKey = null, string? Alg = null);
