// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The user code of a device sign-in (AUTH-07): eight letters from the twenty consonants RFC 8628 (section 6.1) suggests,
/// shown as <c>XXXX-XXXX</c>. Without vowels no word can form, and no letter looks like a digit.
/// </summary>
public static class DeviceUserCode
{
    /// <summary>The letters a user code is made of.</summary>
    public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ";

    /// <summary>The number of letters in a user code, without the dash.</summary>
    public const int Length = 8;

    /// <summary>The longest text <see cref="Normalize"/> looks at, so that a huge input costs nothing.</summary>
    public const int MaxInputLength = 32;

    /// <summary>
    /// Reads a code as a person typed or scanned it: case does not matter, and spaces and dashes are left out.
    /// </summary>
    /// <param name="input">The code as typed.</param>
    /// <returns>The eight letters in upper case, or <c>null</c> when <paramref name="input"/> is not a user code.</returns>
    public static string? Normalize(string? input)
    {
        if (input is null || input.Length > MaxInputLength)
        {
            return null;
        }

        Span<char> letters = stackalloc char[Length];
        var count = 0;
        foreach (var character in input)
        {
            if (character is ' ' or '-')
            {
                continue;
            }

            var upper = char.ToUpperInvariant(character);
            if (count == Length || !Alphabet.Contains(upper, StringComparison.Ordinal))
            {
                return null;
            }

            letters[count++] = upper;
        }

        return count == Length ? new string(letters) : null;
    }

    /// <summary>Formats a normalized code for display: <c>XXXX-XXXX</c>.</summary>
    /// <param name="code">Eight letters, as <see cref="Normalize"/> returns them.</param>
    /// <returns>The code with a dash in the middle.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is not a normalized user code.</exception>
    public static string Format(string code)
    {
        if (Normalize(code) is not { } normalized || !string.Equals(normalized, code, StringComparison.Ordinal))
        {
            throw new ArgumentException("Not a normalized user code.", nameof(code));
        }

        return string.Concat(code.AsSpan(0, Length / 2), "-", code.AsSpan(Length / 2));
    }
}
