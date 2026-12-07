// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Turns the certification a country gave a title into a minimum age in years (DECISIONS.md D-13), so a
/// rating cap works whichever country's system rated the title.
/// </summary>
/// <remarks>
/// A label that has no age (<c>NR</c>, <c>Not Rated</c>, an unknown local code) gives <c>null</c>: the server
/// then treats the title as unrated for that country. The tables cover the systems TMDb returns most often;
/// any country not listed still gets a number when the label is one (<c>12</c>, <c>16+</c>).
/// </remarks>
internal static class ContentRatingNormalizer
{
    /// <summary>The highest minimum age any rating system uses (mirrors <c>Stratos.Core.Items.ContentRating</c>).</summary>
    private const int MaxMinimumAge = 21;

    // Labels that are letters, per country. Keys are compared case-insensitively, without spaces.
    private static readonly Dictionary<string, Dictionary<string, int>> ByCountry = new(StringComparer.Ordinal)
    {
        ["US"] = Table("G=0", "PG=8", "PG-13=13", "R=17", "NC-17=18", "TV-Y=0", "TV-G=0", "TV-Y7=7", "TV-Y7-FV=7", "TV-PG=8", "TV-14=14", "TV-MA=17"),
        ["GB"] = Table("U=0", "PG=8", "12A=12", "12=12", "15=15", "18=18", "R18=18"),
        ["CA"] = Table("G=0", "PG=8", "14A=14", "14=14", "18A=18", "18+=18", "R=18", "A=18", "C=0", "C8=8", "E=0", "Exempt=0"),
        ["AU"] = Table("G=0", "PG=8", "M=15", "MA15+=15", "R18+=18", "X18+=18", "P=0", "C=0", "E=0", "AV15+=15"),
        ["DE"] = Table("FSK ab 0=0", "FSK ab 6=6", "FSK ab 12=12", "FSK ab 16=16", "FSK ab 18=18", "ab 12=12", "ab 16=16", "ab 18=18"),
        ["FR"] = Table("U=0", "TP=0", "Tous publics=0", "-10=10", "-12=12", "-16=16", "-18=18"),
        ["ES"] = Table("A=0", "APTA=0", "TP=0", "Ai=0", "ERI=0", "Película X=18", "7=7", "7i=7", "+7=7", "+10=10", "+12=12", "+13=13", "+16=16", "+18=18", "12=12", "16=16", "18=18"),
        ["IT"] = Table("T=0", "BA=0", "VM14=14", "VM18=18"),
        ["BR"] = Table("L=0", "AL=0"),
        ["NL"] = Table("AL=0"),
        ["JP"] = Table("G=0", "PG12=12", "R15+=15", "R18+=18"),
        ["KR"] = Table("ALL=0", "ALL AGES=0"),
        ["IN"] = Table("U=0", "A=18"),
        ["NZ"] = Table("G=0", "PG=8", "M=16", "R13=13", "R15=15", "R16=16", "R18=18"),
        ["SE"] = Table("Btl=0", "Barntillåten=0", "Från 7 år=7", "Från 11 år=11", "Från 15 år=15"),
        ["NO"] = Table("A=0", "6 år=6", "9 år=9", "12 år=12", "15 år=15", "18 år=18"),
        ["FI"] = Table("S=0", "K-7=7", "K-12=12", "K-16=16", "K-18=18", "K7=7", "K12=12", "K16=16", "K18=18"),
    };

    /// <summary>Reads a certification as a minimum age.</summary>
    /// <param name="country">The country code, upper case.</param>
    /// <param name="certification">The certification as TMDb gives it.</param>
    /// <returns>The age in years (0 to 21), or <c>null</c> when the label does not translate to one.</returns>
    public static int? ToMinimumAge(string country, string certification)
    {
        var label = NormalizeSpaces(certification.Trim());
        if (label.Length == 0)
        {
            return null;
        }

        if (ByCountry.TryGetValue(country, out var table) && table.TryGetValue(label, out var age))
        {
            return age;
        }

        // "12", "16+", "FSK 12", "FSK12": the digits are the age.
        var digits = label.EndsWith('+') ? label[..^1].TrimEnd() : label;
        var numberStart = digits.Length;
        while (numberStart > 0 && char.IsAsciiDigit(digits[numberStart - 1]))
        {
            numberStart--;
        }

        var prefix = digits[..numberStart].Trim();
        if (numberStart < digits.Length
            && (prefix.Length == 0 || prefix.Equals("FSK", StringComparison.OrdinalIgnoreCase))
            && int.TryParse(digits.AsSpan(numberStart), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number <= MaxMinimumAge)
        {
            return number;
        }

        return null;
    }

    private static Dictionary<string, int> Table(params string[] entries)
    {
        var table = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var split = entry.LastIndexOf('=');
            table[NormalizeSpaces(entry[..split])] = int.Parse(entry[(split + 1)..], CultureInfo.InvariantCulture);
        }

        return table;
    }

    private static string NormalizeSpaces(string value) => value.Replace(" ", string.Empty, StringComparison.Ordinal);
}
