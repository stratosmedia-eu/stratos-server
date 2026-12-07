// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Bogus;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// Hostile relative paths for the naming parser: random, very long, deeply nested, control characters, mixed scripts,
/// and the shapes that make a backtracking expression slow. Every random path comes from a seed, so a failure can be
/// reproduced from the seed printed with it.
/// </summary>
internal static class HostileNames
{
    /// <summary>The length of a "very long" path.</summary>
    public const int LongLength = 64 * 1024;

    /// <summary>The longest file or folder name that ext4, NTFS, APFS and SMB accept (255 bytes or UTF-16 units).</summary>
    public const int MaxSegmentLength = 255;

    private static readonly string[] _videoExtensions = [".mkv", ".mp4", ".avi", ".m2ts", ".iso"];

    // The words the expressions look for, so random names often get far into a pattern before it fails.
    private static readonly string[] _namingTokens =
    [
        "S01", "E02", "s1", "e1", "x", "1x2", "Season ", "season", "Episode ", "ep", "pt", "part", "-", " - ", "_", ".", " ",
        "[", "]", "(", ")", "{", "}", "[720p]", "(2020)", "2020.01.31", "31-01-2020", "{tmdb-123}", "[imdbid-tt0123]",
        "{edition-Director's Cut}", "trailer", "-sample", "extras", "1080p", "x264", "0", "1", "23", "456", "7890",
    ];

    private static readonly string[] _scriptTokens =
    [
        "Жизнь", "λόγος", "عربي", "עברית", "日本語", "한국어", "ह\u093Fन\u094Dद\u0940", "ไทย", "Ελλάδα", "ß", "İı",
        "\uD83C\uDFAC", "\uD83D\uDC69\u200D\uD83D\uDCBB", "e\u0301", "\u200F", "\u200E", "\u202E", "\u200D", "\uFEFF",
        "１２", "٣٤", "۵", "\u00A0", "\u3000", "\uFFFD", "\uD800", "\uDC00",
    ];

    /// <summary>
    /// Gets the repeated units that stress the expressions in <c>EpisodePatterns</c>. The comment on each group names
    /// the expressions it is aimed at (E = <c>Expressions</c>, M = <c>MultipleEpisodeExpressions</c>, by index).
    /// </summary>
    public static IReadOnlyList<string> ShapeUnits { get; } =
    [
        // E8, E25: bracket groups, unclosed brackets, empty brackets.
        "[a]", "[1]", "] [", "[", "[]",
        // E0, E13-E16, E22-E24, M*: one folder level per character, and folder names around a slash.
        "a/", "/", "/a ",
        // E0, E5, E14, E16, E22-E24: season and episode markers that never complete.
        "s1", "s1e", "s1 e", "s01e01", "s1x", "s", "season 1", "s1 ",
        // E7, E13, E15, M0-M7: "1x2" markers and multi-episode ranges.
        "1x", "1x2", "1x2-", "1x2-3",
        // E6, E9, E17-E21: "Name - 101", "Foo Bar 889", "01 - Title", "1-12".
        " - 1", "-1", "a 1-", " 1", "1-", "-", "episode 1-",
        // E1, E2, E11, E20: "ep01", "E01.", "pt1", "01.title".
        "e1.", "ep", ".1", "1.", "pt",
        // E3, E4, E10: dates and optimistic "name.102".
        "2020.01.01.", "01.01.2020 ",
        // Every expression: plain text, separators, parentheses.
        "a", " ", "_", "a ", "(",
    ];

    /// <summary>A path of 1 to 10 levels whose names mix naming words, scripts, and the odd control character.</summary>
    /// <param name="random">The seeded random source.</param>
    /// <returns>The path.</returns>
    public static string RandomPath(Randomizer random)
    {
        var depth = random.Number(1, 10);
        var segments = new string[depth];
        for (var i = 0; i < depth; i++)
        {
            segments[i] = Segment(random, random.Bool(0.1f) ? MaxSegmentLength : random.Number(1, 60), TokenMix.All);
        }

        return Join(random, segments);
    }

    /// <summary>A path of about <see cref="LongLength"/> characters, made of names up to <see cref="MaxSegmentLength"/> long.</summary>
    /// <param name="random">The seeded random source.</param>
    /// <returns>The path.</returns>
    public static string LongPath(Randomizer random)
    {
        var segments = new List<string>();
        var length = 0;
        while (length < LongLength)
        {
            var segment = Segment(random, random.Number(1, MaxSegmentLength), TokenMix.All);
            segments.Add(segment);
            length += segment.Length + 1;
        }

        return Join(random, segments);
    }

    /// <summary>A path of about <see cref="LongLength"/> characters, nested thousands of folders deep.</summary>
    /// <param name="random">The seeded random source.</param>
    /// <returns>The path.</returns>
    public static string DeepPath(Randomizer random)
    {
        var segments = new List<string>();
        var length = 0;
        while (length < LongLength)
        {
            var segment = Segment(random, random.Number(1, 12), TokenMix.Naming);
            segments.Add(segment);
            length += segment.Length + 1;
        }

        return Join(random, segments);
    }

    /// <summary>A path whose names are mostly control characters (NUL, line breaks, DEL, C1, separators).</summary>
    /// <param name="random">The seeded random source.</param>
    /// <returns>The path.</returns>
    public static string ControlCharacterPath(Randomizer random)
    {
        var depth = random.Number(1, 6);
        var segments = new string[depth];
        for (var i = 0; i < depth; i++)
        {
            segments[i] = Segment(random, random.Number(1, MaxSegmentLength), TokenMix.Control);
        }

        return Join(random, segments);
    }

    /// <summary>A path whose names mix scripts, right-to-left marks, emoji, combining marks, and lone surrogates.</summary>
    /// <param name="random">The seeded random source.</param>
    /// <returns>The path.</returns>
    public static string MixedScriptPath(Randomizer random)
    {
        var depth = random.Number(1, 6);
        var segments = new string[depth];
        for (var i = 0; i < depth; i++)
        {
            segments[i] = Segment(random, random.Number(1, MaxSegmentLength), TokenMix.Scripts);
        }

        return Join(random, segments);
    }

    /// <summary>
    /// <paramref name="unit"/> repeated into names of 250 characters, joined with <c>/</c> until the path is
    /// <paramref name="length"/> long, then <paramref name="ending"/>.
    /// </summary>
    /// <param name="unit">The repeated text.</param>
    /// <param name="length">The length of the path before <paramref name="ending"/>.</param>
    /// <param name="ending">The text at the end, e.g. an extension.</param>
    /// <returns>The path, with a leading <c>/</c> as the episode parser sees it.</returns>
    public static string Shape(string unit, int length, string ending)
    {
        var builder = new StringBuilder(length + ending.Length + 1);
        builder.Append('/');
        var segmentLength = 0;
        while (builder.Length < length)
        {
            if (segmentLength >= 250)
            {
                builder.Append('/');
                segmentLength = 0;
            }

            builder.Append(unit);
            segmentLength += unit.Length;
        }

        return builder.Append(ending).ToString();
    }

    /// <summary>Describes an input for a failure message: its length and its text, escaped, shortened when long.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The description.</returns>
    public static string Describe(string input)
    {
        const int maxShown = 600;
        var shown = input.Length <= maxShown ? input : input[..(maxShown / 2)] + " ... " + input[^(maxShown / 2)..];
        var builder = new StringBuilder();
        foreach (var c in shown)
        {
            if (char.IsControl(c) || char.IsSurrogate(c) || c is '\u200E' or '\u200F' or '\u202E' or '\uFEFF')
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
            }
            else
            {
                builder.Append(c);
            }
        }

        return $"length {input.Length}: \"{builder}\"";
    }

    private static string Segment(Randomizer random, int length, TokenMix mix)
    {
        var builder = new StringBuilder(length + 16);
        while (builder.Length < length)
        {
            builder.Append(Token(random, mix));
        }

        // Names never contain the separator; the parser splits on it.
        builder.Replace('/', '\\');
        return builder.ToString(0, length);
    }

    private static string Token(Randomizer random, TokenMix mix)
    {
        var roll = random.Number(0, 99);
        return mix switch
        {
            TokenMix.Naming => roll < 70 ? random.ArrayElement(_namingTokens) : random.Char('a', 'z').ToString(),
            TokenMix.Scripts => roll < 70 ? random.ArrayElement(_scriptTokens) : random.ArrayElement(_namingTokens),
            TokenMix.Control => roll < 70 ? ControlCharacter(random) : random.ArrayElement(_namingTokens),
            _ => roll switch
            {
                < 50 => random.ArrayElement(_namingTokens),
                < 75 => random.Char('a', 'z').ToString(),
                < 95 => random.ArrayElement(_scriptTokens),
                _ => ControlCharacter(random),
            },
        };
    }

    private static string ControlCharacter(Randomizer random)
    {
        return random.Number(0, 9) switch
        {
            0 => "\u007F",
            1 => "\u0085",
            2 => "\u2028",
            3 => "\u2029",
            4 => "\r\n",
            _ => random.Char('\0', '\u001F').ToString(),
        };
    }

    private static string Join(Randomizer random, IReadOnlyList<string> segments)
    {
        var path = string.Join('/', segments);
        return random.Bool(0.8f) ? path + random.ArrayElement(_videoExtensions) : path;
    }

    private enum TokenMix
    {
        All,

        Naming,

        Scripts,

        Control,
    }
}
