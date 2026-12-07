// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Comics.Reading;

/// <summary>How text read from a comic is cleaned: no markup or control characters, white space folded, bounded.</summary>
public static partial class ComicText
{
    /// <summary>The largest number of characters in a name or title.</summary>
    public const int MaxLength = 500;

    /// <summary>The largest number of characters in a summary.</summary>
    public const int MaxSummaryLength = 10_000;

    /// <summary>Cleans a name or title.</summary>
    /// <param name="value">The text as found.</param>
    /// <returns>The clean text, or <c>null</c> when nothing is left.</returns>
    public static string? Clean(string? value) => Plain(value, MaxLength, stripTags: false);

    /// <summary>Cleans a summary: markup out, entities decoded, white space folded.</summary>
    /// <param name="value">The text as found.</param>
    /// <returns>The clean text, or <c>null</c>.</returns>
    public static string? Summary(string? value) => Plain(value, MaxSummaryLength, stripTags: true);

    private static string? Plain(string? value, int maxLength, bool stripTags)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Bounded before the tag pattern runs, whose cost grows with the length of an unclosed "<".
        var bounded = value.Length > maxLength * 4 ? value[..(maxLength * 4)] : value;
        var text = stripTags ? WebUtility.HtmlDecode(Tag().Replace(bounded, " ")) : bounded;
        var builder = new StringBuilder(Math.Min(text.Length, maxLength));
        var pendingSpace = false;
        foreach (var character in text.Normalize(NormalizationForm.FormC))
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
            if (builder.Length >= maxLength)
            {
                break;
            }
        }

        if (builder.Length > 0 && char.IsHighSurrogate(builder[^1]))
        {
            builder.Length--;
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}
