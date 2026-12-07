// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity;

/// <summary>The public part of one key in the server's key ring (PQ-02): what can be shown and logged.</summary>
/// <param name="Algorithm">The JOSE name of the key's algorithm (<c>EdDSA</c> for Ed25519).</param>
/// <param name="KeyId">The key ID: the first 16 hexadecimal digits of the SHA-256 of the raw public key.</param>
/// <param name="PublicKey">The raw public key as base64url without padding.</param>
/// <param name="ActiveFor">The purposes this key signs now; empty for an inactive key.</param>
internal sealed record KeyRingEntry(string Algorithm, string KeyId, string PublicKey, IReadOnlySet<KeyPurpose> ActiveFor);
