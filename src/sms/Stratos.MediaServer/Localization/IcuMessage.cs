// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Stratos.MediaServer.Localization;

/// <summary>
/// Fills the placeholders of a catalogue string: <c>{name}</c>, and <c>{count, plural, one {# item} other {# items}}</c> with
/// the plural categories of the language (I18N-04). It is the small part of ICU MessageFormat the catalogue uses
/// (<c>scripts/i18n/check.py</c> checks the strings against it); <c>select</c> is not supported.
/// </summary>
internal static class IcuMessage
{
    /// <summary>Formats a message.</summary>
    /// <param name="pattern">The string from the catalogue.</param>
    /// <param name="language">The language of the string, for its plural rules.</param>
    /// <param name="arguments">The values by placeholder name; a name that has no value stays as <c>{name}</c>.</param>
    /// <returns>The text.</returns>
    public static string Format(string pattern, string language, IReadOnlyDictionary<string, object>? arguments)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return Format(pattern, language, arguments, hash: null);
    }

    /// <summary>Gets the CLDR plural category of a whole number.</summary>
    /// <param name="language">The language tag; only its primary part counts.</param>
    /// <param name="n">The number.</param>
    /// <returns><c>one</c>, <c>two</c>, <c>few</c>, <c>many</c>, or <c>other</c>.</returns>
    public static string PluralCategory(string language, long n)
    {
        n = Math.Abs(n);
        var primary = language.Split('-')[0].ToLowerInvariant();
        return primary switch
        {
            "hr" => n % 10 == 1 && n % 100 != 11 ? "one"
                : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? "few"
                : "other",
            "sl" => (n % 100) switch { 1 => "one", 2 => "two", 3 or 4 => "few", _ => "other" },
            "fr" or "pt" => n <= 1 ? "one" : n != 0 && n % 1_000_000 == 0 ? "many" : "other",
            "es" or "it" => n == 1 ? "one" : n != 0 && n % 1_000_000 == 0 ? "many" : "other",
            _ => n == 1 ? "one" : "other",
        };
    }

    private static string Format(string pattern, string language, IReadOnlyDictionary<string, object>? arguments, string? hash)
    {
        var result = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '#' && hash is not null)
            {
                result.Append(hash);
            }
            else if (c == '{')
            {
                var end = FindClosingBrace(pattern, i);
                if (end < 0)
                {
                    result.Append(pattern, i, pattern.Length - i);
                    break;
                }

                result.Append(FormatArgument(pattern[(i + 1)..end], language, arguments, hash));
                i = end;
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    private static string FormatArgument(string argument, string language, IReadOnlyDictionary<string, object>? arguments, string? hash)
    {
        var parts = argument.Split(',', 3);
        var name = parts[0].Trim();
        if (arguments is null || !arguments.TryGetValue(name, out var value))
        {
            return "{" + argument + "}";
        }

        if (parts.Length < 3 || parts[1].Trim() != "plural")
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        var number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        var branches = ReadBranches(parts[2]);
        var chosen = branches.TryGetValue("=" + number.ToString(CultureInfo.InvariantCulture), out var exact) ? exact
            : branches.TryGetValue(PluralCategory(language, number), out var category) ? category
            : branches.GetValueOrDefault("other") ?? string.Empty;
        return Format(chosen, language, arguments, number.ToString(CultureInfo.InvariantCulture));
    }

    // "one {# item} other {# items}" → { one: "# item", other: "# items" }
    private static Dictionary<string, string> ReadBranches(string text)
    {
        var branches = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        while (i < text.Length)
        {
            var open = text.IndexOf('{', i);
            if (open < 0)
            {
                break;
            }

            var close = FindClosingBrace(text, open);
            if (close < 0)
            {
                break;
            }

            branches[text[i..open].Trim()] = text[(open + 1)..close];
            i = close + 1;
        }

        return branches;
    }

    private static int FindClosingBrace(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}' && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }
}
