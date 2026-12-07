// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Cleans a folder name into a search title and compares it with the titles TMDb returns (GAPS #100, D17). A hit is accepted only
/// when its title is close to the wanted one, so a show is left unmatched rather than matched to the wrong series.
/// </summary>
internal static partial class TitleMatching
{
    /// <summary>The lowest <see cref="Similarity"/> a hit needs: one wrong letter in a title of seven or more letters passes.</summary>
    public const double Threshold = 0.85;

    /// <summary>The lowest <see cref="Similarity"/> a hit needs when its year also matches (±1): TMDb's own title may drop or add a word.</summary>
    public const double YearGatedThreshold = 0.75;

    /// <summary>The lowest <see cref="Similarity"/> for a film chosen among several parts of its collection in the same year.</summary>
    public const double CollectionPartThreshold = 0.5;

    private static readonly Dictionary<string, string> _romans = new(StringComparer.Ordinal)
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10",
    };

    private static readonly string[] _numberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty",
    ];

    /// <summary>Strips a year and stray brackets from a folder title.</summary>
    /// <param name="title">The title as the scanner read it, for example <c>Long Way Up 2020)</c>.</param>
    /// <param name="plainYearAllowed">Whether a trailing year without brackets is a year (series), not part of the name (<c>Blade Runner 2049</c>).</param>
    /// <returns>The title to search for and the year that was removed, or <c>null</c>.</returns>
    public static (string Title, int? Year) Clean(string title, bool plainYearAllowed)
    {
        var text = title.Trim();
        var match = TrailingYear().Match(text);
        if (!match.Success || match.Index == 0)
        {
            return (text.Trim(' ', '(', ')', '[', ']', '-'), null);
        }

        var year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
        var bracketed = match.Groups["open"].Length > 0 || match.Groups["close"].Length > 0;
        if (!bracketed && !plainYearAllowed)
        {
            return (text.Trim(' ', '(', ')', '[', ']', '-'), null);
        }

        var rest = text[..match.Index].Trim(' ', '(', ')', '[', ']', '-');
        return rest.Length == 0 ? (text, null) : (rest, year);
    }

    /// <summary>Gets other spellings to search with when the title itself finds nothing: digits as words and words as digits.</summary>
    /// <param name="title">The cleaned title.</param>
    /// <returns>The variants that differ from <paramref name="title"/>, at most two.</returns>
    public static IReadOnlyList<string> Variants(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var toWords = words.Select(word => NumberToWord(word) is { } spelled ? char.ToUpperInvariant(spelled[0]) + spelled[1..] : word).ToArray();
        var toDigits = words.Select(word => WordToNumber(word) ?? word).ToArray();
        return [.. new[] { string.Join(' ', toWords), string.Join(' ', toDigits) }.Where(each => each != title).Distinct()];
    }

    /// <summary>Removes edition and format words ("Extended", "IMAX", "Director's Cut", …) that no TMDb title carries.</summary>
    /// <param name="title">The cleaned title.</param>
    /// <returns>The title without them; the first word is never removed, and a title that would become empty is returned unchanged.</returns>
    public static string StripEditions(string title)
    {
        var stripped = EditionWords().Replace(title, string.Empty);
        stripped = SpaceRuns().Replace(stripped, " ").Trim(' ', '-', '(', ')', '[', ']', ',');
        return stripped.Length == 0 ? title : stripped;
    }

    /// <summary>Gets the part after a franchise prefix: <c>Batman - The Dark Knight</c> gives <c>The Dark Knight</c>.</summary>
    /// <param name="title">The cleaned title.</param>
    /// <returns>The part after the first " - ", or <c>null</c> when there is none.</returns>
    public static string? AfterPrefix(string title)
    {
        var index = title.IndexOf(" - ", StringComparison.Ordinal);
        if (index <= 0)
        {
            return null;
        }

        var tail = title[(index + 3)..].Trim();
        return tail.Length >= 3 ? tail : null;
    }

    /// <summary>Compares two titles ignoring case, accents, punctuation, a leading "the", &amp; against "and", and numbers as digits, words, roman numerals or superscripts (3, three, III, ³).</summary>
    /// <param name="wanted">The title from the folder.</param>
    /// <param name="found">A title TMDb returned.</param>
    /// <returns>1 for equal titles, down to 0 for nothing in common: one minus the edit distance over the longer length.</returns>
    public static double Similarity(string? wanted, string? found)
    {
        var a = Normalize(wanted);
        var b = Normalize(found);
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        return 1.0 - ((double)Distance(a, b) / Math.Max(a.Length, b.Length));
    }

    private static string Normalize(string? value)
    {
        var tokens = new List<string>();
        var builder = new StringBuilder();
        foreach (var character in Spaced(value ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
            else if (char.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark && character != '\'' && character != '-' && builder.Length > 0)
            {
                tokens.Add(builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            tokens.Add(builder.ToString());
        }

        if (tokens.Count > 1 && tokens[0] == "the")
        {
            tokens.RemoveAt(0);
        }

        return string.Concat(tokens.Select(token => _romans.GetValueOrDefault(token, token)).Select(token => NumberToWord(token) ?? token));
    }

    // Superscript digits become separate digit words ("Alien³" is "Alien 3"); "&" is "and".
    private static string Spaced(string value)
    {
        var builder = new StringBuilder(value.Length + 4);
        foreach (var character in value)
        {
            switch (character)
            {
                case '\u00B9': builder.Append(" 1 "); break;
                case '\u00B2': builder.Append(" 2 "); break;
                case '\u00B3': builder.Append(" 3 "); break;
                case >= '\u2074' and <= '\u2079': builder.Append(' ').Append((char)('4' + (character - '\u2074'))).Append(' '); break;
                case '&': builder.Append(" and "); break;
                default: builder.Append(character); break;
            }
        }

        return builder.ToString();
    }

    private static string? NumberToWord(string token) =>
        int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number < _numberWords.Length ? _numberWords[number] : null;

    private static string? WordToNumber(string token)
    {
        var index = Array.IndexOf(_numberWords, token.ToLowerInvariant());
        return index >= 0 ? index.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    [GeneratedRegex(@"[\s(\[]*(?<open>[(\[])?\s*(?<year>(?:19|20)\d{2})\s*(?<close>[)\]])?\s*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TrailingYear();

    [GeneratedRegex(
        @"(?<=\S\s*[\s(\[-]+)(?:the\s+)?(?:extended|imax|director'?s\s+cut|remastered|unrated|theatrical|uncut|special\s+edition|final\s+cut|ultimate|redux|4k|3d|hdr)(?:\s+(?:cut|edition|version))?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EditionWords();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpaceRuns();
}
