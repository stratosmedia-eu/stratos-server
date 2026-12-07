// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>
/// Turns the language words of a subtitle file name (<c>en</c>, <c>hr</c>, <c>pt-BR</c>, <c>Croatian</c>) into the
/// three-letter ISO 639-2 code that FFmpeg writes for the tracks inside a file (<c>eng</c>, <c>hrv</c>), so embedded and
/// external tracks of one language compare equal (SUB-01).
/// </summary>
public static class LanguageCodes
{
    // alpha-2, ISO 639-2/B (what MKV and FFmpeg use), other three-letter codes and names that mean the same language.
    private static readonly (string Alpha2, string Code, string[] Aliases)[] _languages =
    [
        ("ar", "ara", ["arabic"]),
        ("bg", "bul", ["bulgarian"]),
        ("bs", "bos", ["bosnian", "bosanski"]),
        ("ca", "cat", ["catalan"]),
        ("cs", "cze", ["ces", "czech", "cesky"]),
        ("da", "dan", ["danish"]),
        ("de", "ger", ["deu", "german", "deutsch"]),
        ("el", "gre", ["ell", "greek"]),
        ("en", "eng", ["english"]),
        ("es", "spa", ["spanish", "espanol"]),
        ("et", "est", ["estonian"]),
        ("fa", "per", ["fas", "persian", "farsi"]),
        ("fi", "fin", ["finnish"]),
        ("fr", "fre", ["fra", "french", "francais"]),
        ("he", "heb", ["hebrew"]),
        ("hi", "hin", ["hindi"]),
        ("hr", "hrv", ["scr", "croatian", "hrvatski"]),
        ("hu", "hun", ["hungarian", "magyar"]),
        ("id", "ind", ["indonesian"]),
        ("is", "ice", ["isl", "icelandic"]),
        ("it", "ita", ["italian", "italiano"]),
        ("ja", "jpn", ["japanese"]),
        ("ko", "kor", ["korean"]),
        ("lt", "lit", ["lithuanian"]),
        ("lv", "lav", ["latvian"]),
        ("mk", "mac", ["mkd", "macedonian"]),
        ("ms", "may", ["msa", "malay"]),
        ("nl", "dut", ["nld", "dutch"]),
        ("no", "nor", ["nob", "norwegian"]),
        ("pl", "pol", ["polish", "polski"]),
        ("pt", "por", ["portuguese"]),
        ("ro", "rum", ["ron", "romanian"]),
        ("ru", "rus", ["russian"]),
        ("sk", "slo", ["slk", "slovak"]),
        ("sl", "slv", ["slovenian", "slovene"]),
        ("sq", "alb", ["sqi", "albanian"]),
        ("sr", "srp", ["serbian", "srpski"]),
        ("sv", "swe", ["swedish"]),
        ("th", "tha", ["thai"]),
        ("tr", "tur", ["turkish"]),
        ("uk", "ukr", ["ukrainian"]),
        ("vi", "vie", ["vietnamese"]),
        ("zh", "chi", ["zho", "chinese"]),
    ];

    private static readonly Dictionary<string, string> _byWord = BuildIndex();

    /// <summary>
    /// Reads one word or tag from a file name as a language.
    /// </summary>
    /// <param name="word">The word: a two- or three-letter code, an English or native name, or such a code with a region or script (<c>pt-BR</c>, <c>zh-Hans</c>).</param>
    /// <returns>The ISO 639-2/B code in lower case, with the region or script kept after a hyphen (<c>por-br</c>); <c>null</c> when the word is no known language.</returns>
    public static string? Normalize(string? word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return null;
        }

        var lower = word.Trim().ToLowerInvariant();
        var dash = lower.IndexOf('-', StringComparison.Ordinal);
        var primary = dash < 0 ? lower : lower[..dash];
        if (!_byWord.TryGetValue(primary, out var code))
        {
            return null;
        }

        var rest = dash < 0 ? string.Empty : lower[dash..];
        return rest.Length == 1 || rest.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-') ? null : code + rest;
    }

    /// <summary>
    /// Reads a language for use in a file name that the server writes: a known language and, after a hyphen, at most a
    /// region of two letters (<c>pt-BR</c>) or three digits (<c>es-419</c>). Scripts, variants and free text, which
    /// <see cref="Normalize(string?)"/> accepts when it reads a file name, are refused here, so what a provider sends never
    /// decides the length or the shape of a name on disk.
    /// </summary>
    /// <param name="word">The language as a provider names it.</param>
    /// <returns>The code in lower case, with the region after a hyphen; <c>null</c> when it does not fit.</returns>
    public static string? NormalizeForFileName(string? word)
    {
        if (Normalize(word) is not { } code)
        {
            return null;
        }

        var dash = code.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            return code;
        }

        var region = code[(dash + 1)..];
        return region is [var first, var second] && char.IsAsciiLetterLower(first) && char.IsAsciiLetterLower(second)
            || region is [var one, var two, var three] && char.IsAsciiDigit(one) && char.IsAsciiDigit(two) && char.IsAsciiDigit(three)
            ? code
            : null;
    }

    private static Dictionary<string, string> BuildIndex()
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (alpha2, code, aliases) in _languages)
        {
            index[alpha2] = code;
            index[code] = code;
            foreach (var alias in aliases)
            {
                index[alias] = code;
            }
        }

        return index;
    }
}
