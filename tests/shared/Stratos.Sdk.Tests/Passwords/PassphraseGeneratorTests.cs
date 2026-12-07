// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Sdk.Passwords;

namespace Stratos.Sdk.Tests.Passwords;

/// <summary>Tests for the passphrase suggestion (AUTH-02.5).</summary>
public sealed partial class PassphraseGeneratorTests
{
    /// <summary>Verifies that the word list loaded and is big enough for the entropy the documentation claims.</summary>
    [Fact]
    public void WordCount_Shipped_IsAtLeastThreeThousand() =>
        PassphraseGenerator.WordCount.Should().BeGreaterThanOrEqualTo(3000);

    /// <summary>
    /// Verifies that every suggestion meets the server's rules (14 to 128 characters with a lower-case letter, an
    /// upper-case letter, a digit, and a special character), for every allowed word count.
    /// </summary>
    /// <param name="words">The number of words.</param>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void Generate_AnyWordCount_MeetsThePolicy(int words)
    {
        for (var i = 0; i < 500; i++)
        {
            var phrase = PassphraseGenerator.Generate(words);

            phrase.Length.Should().BeInRange(14, 128);
            phrase.Any(char.IsLower).Should().BeTrue();
            phrase.Any(char.IsUpper).Should().BeTrue();
            phrase.Any(char.IsDigit).Should().BeTrue();
            phrase.Any(c => !char.IsLetterOrDigit(c)).Should().BeTrue();
        }
    }

    /// <summary>Verifies the shape: capitalized words, one repeated separator, three digits.</summary>
    [Fact]
    public void Generate_Default_HasTheDocumentedShape() =>
        Shape().IsMatch(PassphraseGenerator.Generate()).Should().BeTrue();

    /// <summary>Verifies that suggestions differ (a stuck random source would repeat).</summary>
    [Fact]
    public void Generate_ManyTimes_GivesDifferentPhrases()
    {
        var phrases = Enumerable.Range(0, 200).Select(_ => PassphraseGenerator.Generate()).ToHashSet();

        phrases.Count.Should().BeGreaterThan(195);
    }

    /// <summary>Verifies that a word count outside 3 to 8 is refused.</summary>
    /// <param name="words">The number of words.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(9)]
    [InlineData(-1)]
    public void Generate_WordCountOutOfRange_Throws(int words)
    {
        var act = () => PassphraseGenerator.Generate(words);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [GeneratedRegex("^(?:[A-Z][a-z]{3,8}([-_.#!+=])){3}(?:[A-Z][a-z]{3,8}\\1)[0-9]{3}$")]
    private static partial Regex Shape();
}
