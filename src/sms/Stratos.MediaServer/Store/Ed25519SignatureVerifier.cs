// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;
using Stratos.Core.Store;

namespace Stratos.MediaServer.Store;

/// <summary>The NSec (libsodium) implementation of <see cref="ISignatureVerifier"/>.</summary>
internal sealed class Ed25519SignatureVerifier : ISignatureVerifier
{
    private static readonly SignatureAlgorithm _algorithm = SignatureAlgorithm.Ed25519;

    /// <inheritdoc/>
    public bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        signature.Length == _algorithm.SignatureSize
        && PublicKey.TryImport(_algorithm, publicKey, KeyBlobFormat.RawPublicKey, out var key) && key is not null
        && _algorithm.Verify(key, data, signature);
}
