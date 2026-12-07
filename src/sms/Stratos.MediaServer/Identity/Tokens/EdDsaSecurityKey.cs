// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using Microsoft.IdentityModel.Tokens;
using Stratos.Core.Store;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>
/// The server's Ed25519 key as a <see cref="SecurityKey"/>, so the JWT libraries can name it. It holds the
/// <see cref="IServerIdentity"/> and nothing else: the key material stays inside the identity.
/// </summary>
internal sealed class EdDsaSecurityKey : SecurityKey
{
    /// <summary>The JWS algorithm name for Ed25519 (RFC 8037).</summary>
    public const string Algorithm = "EdDSA";

    private readonly string _keyId;

    /// <summary>Initializes the key under its own key ID (<see cref="KeyIdOf"/>).</summary>
    /// <param name="identity">The identity that signs and verifies.</param>
    /// <remarks>The key names its own provider factory, so the libraries never look for a built-in EdDSA provider.</remarks>
    public EdDsaSecurityKey(IServerIdentity identity)
        : this(identity, KeyIdOf(identity))
    {
    }

    /// <summary>Initializes the key under a given key ID.</summary>
    /// <param name="identity">The identity that signs and verifies.</param>
    /// <param name="keyId">The key ID tokens name in their <c>kid</c> header.</param>
    public EdDsaSecurityKey(IServerIdentity identity, string keyId)
    {
        Identity = identity;
        _keyId = keyId;
        CryptoProviderFactory = EdDsaCryptoProviderFactory.Instance;
    }

    /// <summary>Gets the identity behind this key.</summary>
    public IServerIdentity Identity { get; }

    /// <summary>
    /// Gets the key ID that a token names in its <c>kid</c> header (D-39, PQ-01), so a verifier picks the key by
    /// <c>(alg, kid)</c> once the server has more than one.
    /// </summary>
    public override string KeyId
    {
        get => _keyId;
        set => throw new NotSupportedException("The key ID follows from the public key.");
    }

    /// <summary>
    /// Computes the key ID of a server key: the first 16 hexadecimal digits of the SHA-256 of the raw public key, the
    /// same rule as the store keys (<see cref="CatalogKey.IdOf"/>).
    /// </summary>
    /// <param name="identity">The identity whose public key is named.</param>
    /// <returns>The key ID.</returns>
    public static string KeyIdOf(IServerIdentity identity) => CatalogKey.IdOf(Base64Url.DecodeFromChars(identity.PublicKey));

    /// <summary>Gets the size of an Ed25519 public key in bits.</summary>
    public override int KeySize => 256;
}
