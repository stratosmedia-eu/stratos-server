// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Finds the episode number in a file name that has nothing but a number to say it
/// (<c>One-Punch.Man.01.1080p.AnimeRG.[KoTuWa].mkv</c>). Used only for a file inside a recognised season folder, after
/// every expression of <see cref="EpisodePatterns"/> failed; the folder is what makes a bare number safe to read (GAPS #51).
/// </summary>
internal static class BareEpisodeNumber
{
    private const int MinPlausibleYear = 1900;
    private const int MaxPlausibleYear = 2099;

    // Tokens that start the release tags after the title and number: "1080p", "x264", "BluRay". The number is the last
    // one before the first of them, so "Show.2.01.720p" is episode 1 and "Show 5.1" in a title does not matter.
    private static readonly HashSet<string> _tagTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "hevc", "avc", "av1", "bluray", "bd", "bdrip", "brrip", "web", "webrip", "webdl", "hdtv", "dvd", "dvdrip",
        "10bit", "8bit", "aac", "flac", "ac3", "dts", "uhd", "4k", "remux", "dual", "multi", "hdr", "sdr",
    };

    /// <summary>Gets the episode number of a file name.</summary>
    /// <param name="fileName">The file name, with or without extension; bracketed groups (<c>[Group]</c>, <c>(2015)</c>) are ignored.</param>
    /// <returns>The number, or <c>null</c> when the name holds none (or only a year).</returns>
    /// <remarks>
    /// A number is one to four digits between separators (space, dot, underscore, hyphen), optionally followed by a
    /// version (<c>01v2</c>). Linear in the length of the name; a name over <see cref="NamingRegex.MaxInputLength"/> gives <c>null</c>.
    /// </remarks>
    public static int? Find(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (fileName.Length > NamingRegex.MaxInputLength)
        {
            return null;
        }

        var name = VideoFileTypes.IsVideoFile(fileName) ? Path.GetFileNameWithoutExtension(fileName) : fileName;
        int? found = null;
        foreach (var token in Tokens(name))
        {
            if (IsTag(token))
            {
                break;
            }

            if (TryNumber(token, out var number))
            {
                found = number;
            }
        }

        return found;
    }

    // The name without bracketed groups, split at the separators.
    internal static IEnumerable<string> Tokens(string name)
    {
        var depth = 0;
        var current = new System.Text.StringBuilder();
        foreach (var c in name)
        {
            if (c is '[' or '(' or '{')
            {
                depth++;
                continue;
            }

            if (c is ']' or ')' or '}')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth > 0)
            {
                continue;
            }

            if (c is ' ' or '.' or '_' or '-')
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }

                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static bool IsTag(string token)
    {
        if (_tagTokens.Contains(token))
        {
            return true;
        }

        // 1080p, 720p, 480i, 2160p
        if (token.Length is 4 or 5 && token[^1] is 'p' or 'P' or 'i' or 'I' && token[..^1].All(char.IsAsciiDigit))
        {
            return true;
        }

        // x264, x265, h264, h265
        return token.Length == 4 && token[0] is 'x' or 'X' or 'h' or 'H' && token[1..] is "264" or "265";
    }

    private static bool TryNumber(string token, out int number)
    {
        number = 0;
        var digits = 0;
        while (digits < token.Length && char.IsAsciiDigit(token[digits]))
        {
            digits++;
        }

        // "01v2": a revision of episode 1
        var rest = token[digits..];
        if (digits is < 1 or > 4 || !(rest.Length == 0 || (rest.Length == 2 && rest[0] is 'v' or 'V' && char.IsAsciiDigit(rest[1]))))
        {
            return false;
        }

        number = int.Parse(token.AsSpan(0, digits), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        return !(digits == 4 && number is >= MinPlausibleYear and <= MaxPlausibleYear);
    }
}
