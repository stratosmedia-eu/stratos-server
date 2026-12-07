// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Reading;

/// <summary>How the fields read from a book file are cleaned: dates, ISBNs, languages, plain-text descriptions.</summary>
internal static partial class BookFields
{
    /// <summary>The largest number of characters kept of a description.</summary>
    public const int MaxDescriptionLength = 10_000;

    /// <summary>Reads a date as precisely as it is given: <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c> (time and zone dropped).</summary>
    /// <param name="value">The date as written (<c>2004-05-01T00:00:00+00:00</c>, <c>1997</c>).</param>
    /// <returns>The date, or <c>null</c>.</returns>
    public static string? Date(string? value)
    {
        var match = DatePattern().Match(value?.Trim() ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        var year = match.Groups["year"].Value;
        if (!match.Groups["month"].Success)
        {
            return year;
        }

        var month = int.Parse(match.Groups["month"].ValueSpan, CultureInfo.InvariantCulture);
        if (month is < 1 or > 12)
        {
            return year;
        }

        if (!match.Groups["day"].Success)
        {
            return $"{year}-{month:00}";
        }

        var day = int.Parse(match.Groups["day"].ValueSpan, CultureInfo.InvariantCulture);
        return day >= 1 && day <= DateTime.DaysInMonth(int.Parse(year, CultureInfo.InvariantCulture), month)
            ? $"{year}-{month:00}-{day:00}"
            : $"{year}-{month:00}";
    }

    /// <summary>Reads an ISBN from an identifier (<c>urn:isbn:978-0-…</c>, <c>ISBN 0-306-40615-2</c>) and checks its check digit.</summary>
    /// <param name="value">The identifier.</param>
    /// <returns>The ISBN without separators, or <c>null</c> when it is not a valid ISBN-10 or ISBN-13.</returns>
    public static string? Isbn(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64)
        {
            return null;
        }

        var digits = new string([.. value.Where(character => char.IsAsciiDigit(character) || character is 'X' or 'x')]).ToUpperInvariant();
        return digits.Length switch
        {
            13 when !digits.Contains('X', StringComparison.Ordinal) && Checksum13(digits) => digits,
            10 when digits.IndexOf('X', StringComparison.Ordinal) is -1 or 9 && Checksum10(digits) => digits,
            _ => null,
        };
    }

    /// <summary>Reads a language tag.</summary>
    /// <param name="value">The tag as written.</param>
    /// <returns>The tag when it looks like BCP 47 (letters, digits, hyphens, at most 35 characters), else <c>null</c>.</returns>
    public static string? Language(string? value) =>
        value?.Trim() is { Length: > 0 and <= 35 } tag && tag.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ? tag : null;

    /// <summary>Reduces a description to plain text: markup out, entities decoded, white space folded, cut.</summary>
    /// <param name="value">The description, perhaps HTML.</param>
    /// <returns>The text, or <c>null</c>.</returns>
    public static string? Description(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Bounded before the tag pattern runs, whose cost grows with the length of an unclosed "<".
        var bounded = value.Length > MaxDescriptionLength * 4 ? value[..(MaxDescriptionLength * 4)] : value;
        var text = BookText.Clean(WebUtility.HtmlDecode(Tag().Replace(bounded, " ")).ReplaceLineEndings(" "));
        return text is null ? null : text.Length <= MaxDescriptionLength ? text : text[..MaxDescriptionLength];
    }

    private static bool Checksum13(string digits)
    {
        var sum = 0;
        for (var index = 0; index < 13; index++)
        {
            sum += (digits[index] - '0') * (index % 2 == 0 ? 1 : 3);
        }

        return sum % 10 == 0;
    }

    private static bool Checksum10(string digits)
    {
        var sum = 0;
        for (var index = 0; index < 10; index++)
        {
            sum += (digits[index] == 'X' ? 10 : digits[index] - '0') * (10 - index);
        }

        return sum % 11 == 0;
    }

    [GeneratedRegex(@"^(?<year>[0-9]{4})(-(?<month>[0-9]{2})(-(?<day>[0-9]{2}))?)?", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}
