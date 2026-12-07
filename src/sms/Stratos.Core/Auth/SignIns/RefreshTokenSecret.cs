// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// Makes refresh tokens and their hashes. A token is 256 random bits, so a plain SHA-256 hash is enough to store: there
/// is nothing to guess, unlike a password.
/// </summary>
public static class RefreshTokenSecret
{
    private const int Bytes = 32;

    /// <summary>The longest text that can be a token; anything longer is refused without hashing.</summary>
    public const int MaxLength = 64;

    /// <summary>Makes a new token.</summary>
    /// <returns>The token as the client gets it (base64url, 43 characters) and its hash for storage.</returns>
    public static (string Token, byte[] Hash) New()
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(Bytes));
        return (token, Hash(token));
    }

    /// <summary>Hashes a token a client sent.</summary>
    /// <param name="token">The token as the client sent it.</param>
    /// <returns>The hash to look it up by.</returns>
    public static byte[] Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
