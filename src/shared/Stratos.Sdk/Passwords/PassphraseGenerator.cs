// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Sdk.Passwords;

/// <summary>
/// Suggests a password that is easy to read and type and meets the server's password policy: capitalized common
/// words, one separator symbol, and a few digits, for example <c>Tiger#Piano#Cloud#Maple#482</c>.
/// </summary>
/// <remarks>
/// Four words from a list of about 3,300 give about 47 bits, the separator and three digits about 13 more. That is
/// a good password for a household server whose sign-in is rate limited and hashed with Argon2id, not a vault key.
/// Randomness comes from <see cref="RandomNumberGenerator"/>.
/// </remarks>
public static class PassphraseGenerator
{
    private const string ResourceName = "Stratos.Sdk.Passwords.passphrase-words.txt";
    private const string Separators = "-_.#!+=";
    private static readonly Lazy<string[]> _words = new(LoadWords);

    /// <summary>Gets the number of words the suggestion can draw from.</summary>
    public static int WordCount => _words.Value.Length;

    /// <summary>Creates a suggestion.</summary>
    /// <param name="words">How many words, from 3 to 8 (the default 4 gives about 60 bits).</param>
    /// <returns>A new passphrase: capitalized words, one separator between them, and three digits at the end.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="words"/> is outside 3 to 8.</exception>
    public static string Generate(int words = 4)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(words, 3);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(words, 8);

        var list = _words.Value;
        var separator = Separators[RandomNumberGenerator.GetInt32(Separators.Length)];
        var builder = new StringBuilder();
        for (var i = 0; i < words; i++)
        {
            var word = list[RandomNumberGenerator.GetInt32(list.Length)];
            builder.Append(char.ToUpperInvariant(word[0])).Append(word, 1, word.Length - 1).Append(separator);
        }

        return builder.Append(RandomNumberGenerator.GetInt32(100, 1000)).ToString();
    }

    private static string[] LoadWords()
    {
        using var stream = typeof(PassphraseGenerator).GetTypeInfo().Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        var words = new List<string>();
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            words.Add(line);
        }

        return [.. words];
    }
}
