// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Stratos.Core.Store;

/// <summary>A public key a store signs its catalog with, and its key ID (ORB-01).</summary>
public sealed record CatalogKey
{
    /// <summary>The length of a raw Ed25519 public key, in bytes.</summary>
    public const int PublicKeyLength = 32;

    /// <summary>Initializes a new instance of the <see cref="CatalogKey"/> class.</summary>
    /// <param name="publicKey">The raw 32-byte Ed25519 public key.</param>
    /// <param name="notAfter">
    /// When the server stops trusting the key, or <c>null</c> for no end. Pinned official keys always have one, so a
    /// leaked key stops working on servers that were never updated (docs/plugins/orbit-format.md, key rotation).
    /// </param>
    /// <exception cref="ArgumentException">Thrown when the key is not 32 bytes.</exception>
    public CatalogKey(ReadOnlySpan<byte> publicKey, DateTimeOffset? notAfter = null)
    {
        if (publicKey.Length != PublicKeyLength)
        {
            throw new ArgumentException($"An Ed25519 public key has {PublicKeyLength} bytes.", nameof(publicKey));
        }

        PublicKey = publicKey.ToArray();
        KeyId = IdOf(publicKey);
        NotAfter = notAfter;
    }

    /// <summary>Gets when the server stops trusting the key, or <c>null</c> for no end.</summary>
    public DateTimeOffset? NotAfter { get; }

    /// <summary>Gets the raw public key.</summary>
    public IReadOnlyList<byte> PublicKey { get; }

    /// <summary>Gets the key ID: the first 16 hexadecimal digits (lowercase) of the SHA-256 of the raw public key.</summary>
    public string KeyId { get; }

    /// <summary>Computes the key ID of a raw public key.</summary>
    /// <param name="publicKey">The raw public key.</param>
    /// <returns>The key ID.</returns>
    public static string IdOf(ReadOnlySpan<byte> publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey))[..16];
}
