// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// The Ed25519 public keys of the registration authority a node, a server or a client trusts (PROTOCOL.md section 13). They are
/// configured, never fetched: everything the authority signs is checked offline against them. More than one key lets the
/// authority move to a new key while certificates of the old one are still valid.
/// </summary>
public sealed class RelayAuthorityKeys
{
    /// <summary>The most keys one trust set holds.</summary>
    public const int MaxKeys = 8;

    private readonly (byte[] Raw, PublicKey Key)[] _keys;

    /// <summary>Creates the trust set.</summary>
    /// <param name="keys">The raw 32-byte Ed25519 public keys; 1 to <see cref="MaxKeys"/>.</param>
    /// <exception cref="ArgumentException">Thrown when there is no key, too many, or one is not a valid Ed25519 key.</exception>
    public RelayAuthorityKeys(IEnumerable<ReadOnlyMemory<byte>> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var list = new List<(byte[], PublicKey)>();
        foreach (var key in keys)
        {
            if (key.Length != RelayRegistrationTranscript.PublicKeyBytes
                || !PublicKey.TryImport(SignatureAlgorithm.Ed25519, key.Span, KeyBlobFormat.RawPublicKey, out var publicKey) || publicKey is null)
            {
                throw new ArgumentException("An authority key is not a valid Ed25519 public key.", nameof(keys));
            }

            list.Add((key.ToArray(), publicKey));
        }

        if (list.Count is 0 or > MaxKeys)
        {
            throw new ArgumentException($"The trust set needs 1 to {MaxKeys} authority keys.", nameof(keys));
        }

        _keys = [.. list];
    }

    /// <summary>Reads a trust set from its configuration form: base64url keys separated by commas.</summary>
    /// <param name="text">The configured keys.</param>
    /// <returns>The trust set.</returns>
    /// <exception cref="ArgumentException">Thrown when a key is not in its exact form.</exception>
    public static RelayAuthorityKeys Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var keys = new List<ReadOnlyMemory<byte>>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!RelayEncoding.TryDecodeExact(part, RelayRegistrationTranscript.PublicKeyBytes, out var key))
            {
                throw new ArgumentException("An authority key is not 32 bytes of unpadded base64url.", nameof(text));
            }

            keys.Add(key);
        }

        return new RelayAuthorityKeys(keys);
    }

    /// <summary>Verifies a signature made by one of the trusted keys.</summary>
    /// <param name="authorityKey">The key the document names; it must be one of the trusted keys.</param>
    /// <param name="transcript">The signed bytes.</param>
    /// <param name="signature">The 64-byte signature.</param>
    /// <returns><c>true</c> when the named key is trusted and the signature verifies with it.</returns>
    public bool Verify(ReadOnlySpan<byte> authorityKey, ReadOnlySpan<byte> transcript, ReadOnlySpan<byte> signature)
    {
        foreach (var (raw, key) in _keys)
        {
            if (CryptographicOperations.FixedTimeEquals(raw, authorityKey))
            {
                return SignatureAlgorithm.Ed25519.Verify(key, transcript, signature);
            }
        }

        return false;
    }
}
