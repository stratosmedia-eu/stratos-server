// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity;

/// <summary>
/// Who this server is: its stable identifier and its Ed25519 key pair. Clients see the public half before
/// they sign in; the private half never leaves this type.
/// </summary>
internal interface IServerIdentity
{
    /// <summary>Gets the stable identifier of the server. It survives restarts, renames, and address changes.</summary>
    Guid Id { get; }

    /// <summary>Gets the server's Ed25519 public key: 32 raw bytes as base64url without padding (43 characters).</summary>
    string PublicKey { get; }

    /// <summary>
    /// Gets the Ed25519 key behind <see cref="PublicKey"/>, for the relay registration (<c>RelayServerConnection</c>), which
    /// signs with an NSec key. It is never exported.
    /// </summary>
    NSec.Cryptography.Key IdentityKey { get; }

    /// <summary>Signs data with the server's private key (the key active for <see cref="KeyPurpose.Token"/>).</summary>
    /// <param name="data">The bytes to sign.</param>
    /// <returns>The 64-byte Ed25519 signature.</returns>
    byte[] Sign(ReadOnlySpan<byte> data);

    /// <summary>Checks a signature against the server's public key.</summary>
    /// <param name="data">The bytes that were signed.</param>
    /// <param name="signature">The signature to check.</param>
    /// <returns><c>true</c> when this server's key produced <paramref name="signature"/> for <paramref name="data"/>.</returns>
    bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);

    /// <summary>Signs data with the key that is active for a purpose (D-39, PQ-02).</summary>
    /// <param name="purpose">What the signature is for.</param>
    /// <param name="data">The bytes to sign.</param>
    /// <returns>The 64-byte Ed25519 signature.</returns>
    byte[] Sign(KeyPurpose purpose, ReadOnlySpan<byte> data);

    /// <summary>Gets the key ID of the key that is active for a purpose.</summary>
    /// <param name="purpose">The purpose.</param>
    /// <returns>The key ID: 16 hexadecimal digits.</returns>
    string KeyIdFor(KeyPurpose purpose);

    /// <summary>Checks a signature against one key of the server's key ring, active or not, found by its key ID.</summary>
    /// <param name="keyId">The key ID the signed object names.</param>
    /// <param name="data">The bytes that were signed.</param>
    /// <param name="signature">The signature to check.</param>
    /// <returns><c>true</c> when the ring has that key and it produced <paramref name="signature"/> for <paramref name="data"/>.</returns>
    /// <remarks>
    /// The key's purpose is not checked (AUD-02c.3, decided 2026-10-24): the ring keeps only the purposes a key is active for
    /// now, so a retired key has none and a purpose check would refuse every old checkpoint after a key change; and a ring
    /// made from the first key (D-39) uses one key for every purpose anyway. Signatures of different kinds are kept apart by
    /// what is signed instead, and every signed form starts differently: a JWT's signing input with <c>eyJ</c> (Base64url of
    /// <c>{"</c>), a stream token with its domain prefix <c>stratos-stream-token\n</c>, an audit checkpoint with <c>{</c>
    /// and its <c>type</c> field. A new signed form must start with its own prefix too (a test pins these three). A purpose
    /// history in the ring (a new ring format) is the way to add the check later.
    /// </remarks>
    bool Verify(string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
}
