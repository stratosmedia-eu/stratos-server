// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>Checks Ed25519 signatures. Core has no Ed25519 of its own; the host implements this with NSec.</summary>
public interface ISignatureVerifier
{
    /// <summary>Checks one Ed25519 signature.</summary>
    /// <param name="publicKey">The raw 32-byte public key.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="signature">The 64-byte signature.</param>
    /// <returns><c>true</c> when the signature is valid for the data and the key; <c>false</c> otherwise, also for a malformed key or signature.</returns>
    bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
}
