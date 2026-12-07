// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.IdentityModel.Tokens;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>
/// The keys an access token may be verified with, each under its <c>(alg, kid)</c> pair (D-39, PQ-01). Today that is
/// the one server key; the key ring (PQ-02) adds the others.
/// </summary>
internal sealed class TokenVerificationKeys
{
    private readonly EdDsaSecurityKey[] _keys;

    /// <summary>Initializes the list with the server's key.</summary>
    /// <param name="identity">The server identity.</param>
    /// <remarks>
    /// The same key is also listed under the server's ID, the <c>kid</c> that tokens carried before PQ-01, so tokens
    /// issued just before an upgrade keep working for the rest of their 15 minutes. That entry can go one release after
    /// PQ-01 ships.
    /// </remarks>
    public TokenVerificationKeys(IServerIdentity identity) =>
        _keys = [new EdDsaSecurityKey(identity), new EdDsaSecurityKey(identity, identity.Id.ToString("D"))];

    /// <summary>Gets every verification key.</summary>
    public IReadOnlyList<SecurityKey> Keys => _keys;

    /// <summary>Finds the key a token names.</summary>
    /// <param name="algorithm">The token's <c>alg</c> header.</param>
    /// <param name="keyId">The token's <c>kid</c> header.</param>
    /// <returns>The matching key, or nothing when the pair is unknown (the token is then refused).</returns>
    public IEnumerable<SecurityKey> Find(string? algorithm, string? keyId) =>
        string.Equals(algorithm, EdDsaSecurityKey.Algorithm, StringComparison.Ordinal)
            ? _keys.Where(key => string.Equals(key.KeyId, keyId, StringComparison.Ordinal))
            : [];
}
