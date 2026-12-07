// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Music.Model;

/// <summary>The text rules of the music model: clean values from tags, compare names, check dates and codes.</summary>
public static partial class MusicText
{
    /// <summary>The longest name, title, or credit kept; longer tag values are cut (the same limit as an item title).</summary>
    public const int MaxLength = 500;

    /// <summary>
    /// Cleans a value read from a tag: Unicode normalization form C, control characters removed, white space folded
    /// to single spaces, and trimmed; at most <see cref="MaxLength"/> characters.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The clean value, or <c>null</c> when nothing is left.</returns>
    public static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.IsControl(character))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        if (builder.Length == 0)
        {
            return null;
        }

        // Never cut a surrogate pair in half.
        var length = Math.Min(builder.Length, MaxLength);
        if (length < builder.Length && char.IsHighSurrogate(builder[length - 1]))
        {
            length--;
        }

        return builder.ToString(0, length);
    }

    /// <summary>
    /// Gets the form two names are compared in: <see cref="Clean"/>, then lower case (invariant culture), so
    /// "AC/DC", "ac/dc" and " AC/DC " are one artist.
    /// </summary>
    /// <param name="value">A name.</param>
    /// <returns>The comparison form, or <c>null</c> when the name is empty.</returns>
    public static string? Fold(string? value) => Clean(value)?.ToLowerInvariant();

    /// <summary>Checks a release date as precise as the tags are: <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>, a real date, year 1 or later.</summary>
    /// <param name="value">The date text.</param>
    /// <returns><c>true</c> when the text is such a date.</returns>
    public static bool IsReleaseDate(string? value)
    {
        if (value is null || !ReleaseDatePattern().IsMatch(value))
        {
            return false;
        }

        var year = int.Parse(value.AsSpan(0, 4), CultureInfo.InvariantCulture);
        if (year < 1)
        {
            return false;
        }

        if (value.Length == 4)
        {
            return true;
        }

        var month = int.Parse(value.AsSpan(5, 2), CultureInfo.InvariantCulture);
        if (month is < 1 or > 12)
        {
            return false;
        }

        return value.Length == 7 || int.Parse(value.AsSpan(8, 2), CultureInfo.InvariantCulture) is var day && day >= 1 && day <= DateTime.DaysInMonth(year, month);
    }

    /// <summary>Checks an International Standard Recording Code in its compact form (<c>GBAYE6300412</c>).</summary>
    /// <param name="value">The code.</param>
    /// <returns><c>true</c> when it has the form of an ISRC.</returns>
    public static bool IsIsrc(string? value) => value is not null && IsrcPattern().IsMatch(value);

    [GeneratedRegex(@"^[0-9]{4}(-[0-9]{2}(-[0-9]{2})?)?\z")]
    private static partial Regex ReleaseDatePattern();

    [GeneratedRegex(@"^[A-Z]{2}[A-Z0-9]{3}[0-9]{7}\z")]
    private static partial Regex IsrcPattern();
}
