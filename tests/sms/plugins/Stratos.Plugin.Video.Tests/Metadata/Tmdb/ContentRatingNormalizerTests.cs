// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests the translation of a country's certification to a minimum age (D-13).</summary>
public sealed class ContentRatingNormalizerTests
{
    /// <summary>Verifies every label in the normalizer's country tables maps to its minimum age.</summary>
    /// <param name="country">The country code.</param>
    /// <param name="certification">The label as the country's rating system writes it.</param>
    /// <param name="expected">The minimum age the table gives for that label.</param>
    [Theory]
    [InlineData("US", "G", 0)]
    [InlineData("US", "PG", 8)]
    [InlineData("US", "PG-13", 13)]
    [InlineData("US", "R", 17)]
    [InlineData("US", "NC-17", 18)]
    [InlineData("US", "TV-Y", 0)]
    [InlineData("US", "TV-G", 0)]
    [InlineData("US", "TV-Y7", 7)]
    [InlineData("US", "TV-Y7-FV", 7)]
    [InlineData("US", "TV-PG", 8)]
    [InlineData("US", "TV-14", 14)]
    [InlineData("US", "TV-MA", 17)]
    [InlineData("GB", "U", 0)]
    [InlineData("GB", "PG", 8)]
    [InlineData("GB", "12A", 12)]
    [InlineData("GB", "12", 12)]
    [InlineData("GB", "15", 15)]
    [InlineData("GB", "18", 18)]
    [InlineData("GB", "R18", 18)]
    [InlineData("CA", "G", 0)]
    [InlineData("CA", "PG", 8)]
    [InlineData("CA", "14A", 14)]
    [InlineData("CA", "14", 14)]
    [InlineData("CA", "18A", 18)]
    [InlineData("CA", "18+", 18)]
    [InlineData("CA", "R", 18)]
    [InlineData("CA", "A", 18)]
    [InlineData("CA", "C", 0)]
    [InlineData("CA", "C8", 8)]
    [InlineData("AU", "G", 0)]
    [InlineData("AU", "PG", 8)]
    [InlineData("AU", "M", 15)]
    [InlineData("AU", "MA15+", 15)]
    [InlineData("AU", "MA 15+", 15)]
    [InlineData("AU", "R18+", 18)]
    [InlineData("AU", "R 18+", 18)]
    [InlineData("AU", "X18+", 18)]
    [InlineData("AU", "X 18+", 18)]
    [InlineData("AU", "P", 0)]
    [InlineData("AU", "C", 0)]
    [InlineData("AU", "E", 0)]
    [InlineData("AU", "AV 15+", 15)]
    [InlineData("CA", "E", 0)]
    [InlineData("CA", "Exempt", 0)]
    [InlineData("DE", "FSK ab 0", 0)]
    [InlineData("DE", "FSK ab 6", 6)]
    [InlineData("DE", "FSK ab 12", 12)]
    [InlineData("DE", "FSK ab 16", 16)]
    [InlineData("DE", "FSK ab 18", 18)]
    [InlineData("DE", "ab 12", 12)]
    [InlineData("DE", "ab 16", 16)]
    [InlineData("DE", "ab 18", 18)]
    [InlineData("FR", "Tous publics", 0)]
    [InlineData("FR", "-10", 10)]
    [InlineData("FR", "-12", 12)]
    [InlineData("FR", "-16", 16)]
    [InlineData("FR", "-18", 18)]
    [InlineData("ES", "Ai", 0)]
    [InlineData("ES", "7i", 7)]
    [InlineData("ES", "Película X", 18)]
    [InlineData("ES", "ERI", 0)]
    [InlineData("ES", "+7", 7)]
    [InlineData("ES", "+10", 10)]
    [InlineData("ES", "+12", 12)]
    [InlineData("ES", "+13", 13)]
    [InlineData("ES", "+16", 16)]
    [InlineData("ES", "+18", 18)]
    [InlineData("SE", "Barntillåten", 0)]
    [InlineData("SE", "Från 7 år", 7)]
    [InlineData("SE", "Från 11 år", 11)]
    [InlineData("SE", "Från 15 år", 15)]
    [InlineData("NO", "A", 0)]
    [InlineData("NO", "6 år", 6)]
    [InlineData("NO", "9 år", 9)]
    [InlineData("NO", "12 år", 12)]
    [InlineData("NO", "15 år", 15)]
    [InlineData("NO", "18 år", 18)]
    [InlineData("FI", "S", 0)]
    [InlineData("FI", "K-7", 7)]
    [InlineData("FI", "K-12", 12)]
    [InlineData("FI", "K-16", 16)]
    [InlineData("FI", "K-18", 18)]
    [InlineData("FI", "K7", 7)]
    [InlineData("FI", "K12", 12)]
    [InlineData("FI", "K16", 16)]
    [InlineData("FI", "K18", 18)]
    [InlineData("FR", "U", 0)]
    [InlineData("FR", "TP", 0)]
    [InlineData("ES", "A", 0)]
    [InlineData("ES", "APTA", 0)]
    [InlineData("ES", "TP", 0)]
    [InlineData("ES", "7", 7)]
    [InlineData("ES", "12", 12)]
    [InlineData("ES", "16", 16)]
    [InlineData("ES", "18", 18)]
    [InlineData("IT", "T", 0)]
    [InlineData("IT", "BA", 0)]
    [InlineData("IT", "VM14", 14)]
    [InlineData("IT", "VM18", 18)]
    [InlineData("BR", "L", 0)]
    [InlineData("BR", "AL", 0)]
    [InlineData("NL", "AL", 0)]
    [InlineData("JP", "G", 0)]
    [InlineData("JP", "PG12", 12)]
    [InlineData("JP", "R15+", 15)]
    [InlineData("JP", "R18+", 18)]
    [InlineData("KR", "ALL", 0)]
    [InlineData("KR", "ALL AGES", 0)]
    [InlineData("IN", "U", 0)]
    [InlineData("IN", "A", 18)]
    [InlineData("NZ", "G", 0)]
    [InlineData("NZ", "PG", 8)]
    [InlineData("NZ", "M", 16)]
    [InlineData("NZ", "R13", 13)]
    [InlineData("NZ", "R15", 15)]
    [InlineData("NZ", "R16", 16)]
    [InlineData("NZ", "R18", 18)]
    public void ToMinimumAge_TableLabel_GivesTheTableAge(string country, string certification, int expected) =>
        ContentRatingNormalizer.ToMinimumAge(country, certification).Should().Be(expected);

    /// <summary>Verifies a label with no age in the country's table gives <c>null</c> (unrated).</summary>
    /// <param name="country">The country code.</param>
    /// <param name="certification">The label that has no age.</param>
    [Theory]
    [InlineData("US", "NR")]
    [InlineData("US", "Not Rated")]
    [InlineData("GB", "Unrated")]
    [InlineData("XX", "Unrated Cut")]
    [InlineData("DE", "Not Rated")]
    [InlineData("DE", "")]
    [InlineData("DE", "   ")]
    public void ToMinimumAge_LabelWithoutAge_GivesNull(string country, string certification) =>
        ContentRatingNormalizer.ToMinimumAge(country, certification).Should().BeNull();

    /// <summary>Verifies a bare or prefixed number is read as the age, also for a country without a table.</summary>
    /// <param name="country">The country code.</param>
    /// <param name="certification">The label with its age.</param>
    /// <param name="expected">The age in years.</param>
    [Theory]
    [InlineData("DE", "0", 0)]
    [InlineData("DE", "6", 6)]
    [InlineData("DE", "12", 12)]
    [InlineData("DE", "FSK 16", 16)]
    [InlineData("DE", "FSK12", 12)]
    [InlineData("DE", "18", 18)]
    [InlineData("FR", "10", 10)]
    [InlineData("RU", "16+", 16)]
    [InlineData("RU", "21", 21)]
    public void ToMinimumAge_NumericLabel_ReadsTheDigits(string country, string certification, int expected) =>
        ContentRatingNormalizer.ToMinimumAge(country, certification).Should().Be(expected);

    /// <summary>Verifies a number above the highest minimum age (21) is not read as an age.</summary>
    [Fact]
    public void ToMinimumAge_NumberAboveMaximum_GivesNull() =>
        ContentRatingNormalizer.ToMinimumAge("DE", "99").Should().BeNull();

    /// <summary>Verifies table labels are matched without regard to letter case.</summary>
    [Fact]
    public void ToMinimumAge_LowerCaseTableLabel_MatchesTheTable() =>
        ContentRatingNormalizer.ToMinimumAge("US", "tv-ma").Should().Be(17);

    /// <summary>Verifies surrounding spaces are ignored before the label is matched.</summary>
    [Fact]
    public void ToMinimumAge_LabelWithSpaces_IsTrimmed() =>
        ContentRatingNormalizer.ToMinimumAge("GB", "  12A ").Should().Be(12);
}
