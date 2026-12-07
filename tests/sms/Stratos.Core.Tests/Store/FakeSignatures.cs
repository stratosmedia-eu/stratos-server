// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Stratos.Core.Store;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.Core.Tests.Store;

/// <summary>
/// A stand-in for Ed25519 in Core's tests (Core has no Ed25519): a "signature" is the SHA-512 of the key and the signed
/// bytes. The real algorithm is tested in the host's tests; here only who signed what matters.
/// </summary>
internal sealed class FakeSignatures : ISignatureVerifier
{
    /// <inheritdoc/>
    public bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        signature.SequenceEqual(Sign(publicKey, data));

    /// <summary>Makes a new random "key".</summary>
    /// <returns>32 random bytes.</returns>
    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(CatalogKey.PublicKeyLength);

    /// <summary>Signs a catalog index with the given keys, each signature carrying its key.</summary>
    /// <param name="index">The index.</param>
    /// <param name="keys">The keys.</param>
    /// <returns>The signed catalog.</returns>
    public static SignedCatalogDto SignedCatalog(CatalogIndexDto index, params byte[][] keys)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(index, StratosJson.Options);
        return new SignedCatalogDto(
            Base64Url.EncodeToString(payload),
            [.. keys.Select(key => new CatalogSignatureDto(
                CatalogKey.IdOf(key), Base64Url.EncodeToString(Sign(key, CatalogVerifier.SignedBytes(payload))), Base64Url.EncodeToString(key)))]);
    }

    private static byte[] Sign(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data) => SHA512.HashData([.. key, .. data]);
}
