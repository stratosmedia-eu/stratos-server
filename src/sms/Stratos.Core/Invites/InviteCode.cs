// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;

namespace Stratos.Core.Invites;

/// <summary>
/// The secret of an invite (PROF-01): twelve characters from an alphabet without look-alikes (no <c>0 O 1 I</c>), shown
/// in groups of four (<c>K7QM-3XPA-RW9D</c>), 60 bits. Stored only as a SHA-256 hash of its normalized form.
/// </summary>
/// <remarks>
/// 60 bits is enough because guessing is bounded by the sign-in rate limit (at most 20 tries a minute per address) and
/// the invite's expiry; a code is not a password that has to survive an offline attack, and the hash is not salted for
/// the same reason (it is looked up by its hash).
/// </remarks>
public static class InviteCode
{
    /// <summary>The characters a code is made of.</summary>
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>The number of characters in a code, without the dashes.</summary>
    public const int Length = 12;

    /// <summary>The longest text accepted as a code (with dashes and spaces); anything longer is refused without hashing.</summary>
    public const int MaxInputLength = 32;

    /// <summary>Makes a new code.</summary>
    /// <returns>The code as the person sees it, with dashes, and its hash for storage.</returns>
    public static (string Code, byte[] Hash) New()
    {
        var code = RandomNumberGenerator.GetString(Alphabet, Length);
        return ($"{code[..4]}-{code[4..8]}-{code[8..]}", HashNormalized(code));
    }

    /// <summary>Hashes a code a person typed: dashes and spaces are ignored, and so is the case.</summary>
    /// <param name="typed">The code as typed.</param>
    /// <returns>The hash to look the invite up by, or <c>null</c> when the text cannot be a code.</returns>
    public static byte[]? Hash(string? typed)
    {
        if (typed is not { Length: > 0 and <= MaxInputLength })
        {
            return null;
        }

        var normal = new string([.. typed.Where(each => each is not ('-' or ' ')).Select(char.ToUpperInvariant)]);
        return normal.Length == Length && normal.All(Alphabet.Contains) ? HashNormalized(normal) : null;
    }

    private static byte[] HashNormalized(string code) => SHA256.HashData(Encoding.ASCII.GetBytes(code));
}
