// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Music.Lyrics;

/// <summary>
/// Reads LRC lyrics (<c>[mm:ss.xx]words</c>) and plain lyrics, and writes the normalized LRC form that is stored.
/// </summary>
/// <remarks>
/// Understood: several times on one line (<c>[00:12.00][01:30.00]Chorus</c>), <c>mm:ss</c> with no fraction or with
/// one to three digits, the <c>[offset:+/-ms]</c> tag (a positive offset shows lines earlier, as the LRC convention has
/// it); other tags (<c>[ar:]</c>, <c>[ti:]</c>, …) are dropped; word times of enhanced LRC (<c>&lt;00:12.34&gt;</c>) are
/// removed. Text with no timed line at all is plain lyrics.
/// </remarks>
public static partial class LrcParser
{
    /// <summary>The most text kept, in characters; longer lyrics are cut at a line.</summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>Reads lyrics.</summary>
    /// <param name="text">LRC or plain text.</param>
    /// <returns>The synced lines (empty for plain text) and the plain words (<c>null</c> when there are none).</returns>
    public static (IReadOnlyList<LyricsLine> Lines, string? Plain) Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ([], null);
        }

        var rows = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var offset = 0L;
        var lines = new List<LyricsLine>();
        var untimed = new List<string>();
        foreach (var raw in rows)
        {
            var row = raw.Trim();
            if (OffsetTag().Match(row) is { Success: true } offsetMatch)
            {
                offset = long.Parse(offsetMatch.Groups["ms"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                continue;
            }

            var times = new List<long>();
            var rest = row;
            while (TimeTag().Match(rest) is { Success: true } time)
            {
                times.Add(ToMs(time));
                rest = rest[time.Length..];
            }

            if (times.Count == 0)
            {
                if (!OtherTag().IsMatch(row))
                {
                    untimed.Add(row);
                }

                continue;
            }

            var words = Clean(WordTime().Replace(rest, string.Empty));
            lines.AddRange(times.Select(at => new LyricsLine(Math.Max(0, at - offset), words)));
        }

        if (lines.Count > 0)
        {
            var ordered = lines.OrderBy(line => line.TimeMs).ToList();
            var plain = Cut(string.Join('\n', ordered.Select(line => line.Text).Where(words => words.Length > 0)));
            return plain is null ? ([], null) : (ordered, plain);
        }

        return ([], Cut(string.Join('\n', TrimBlankEdges(untimed))));
    }

    /// <summary>Writes lines in the stored LRC form: <c>[mm:ss.xx]words</c>, one per line, in time order.</summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The LRC text.</returns>
    public static string Format(IEnumerable<LyricsLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var builder = new StringBuilder();
        foreach (var line in lines.OrderBy(line => line.TimeMs))
        {
            var minutes = line.TimeMs / 60_000;
            var seconds = line.TimeMs % 60_000 / 1000;
            var hundredths = line.TimeMs % 1000 / 10;
            builder.Append(CultureInfo.InvariantCulture, $"[{minutes:D2}:{seconds:D2}.{hundredths:D2}]{line.Text}\n");
        }

        return builder.ToString().TrimEnd('\n');
    }

    private static long ToMs(Match time)
    {
        var minutes = long.Parse(time.Groups["m"].Value, CultureInfo.InvariantCulture);
        var seconds = long.Parse(time.Groups["s"].Value, CultureInfo.InvariantCulture);
        var fraction = time.Groups["f"].Success ? time.Groups["f"].Value : string.Empty;
        var ms = fraction.Length switch
        {
            0 => 0,
            1 => long.Parse(fraction, CultureInfo.InvariantCulture) * 100,
            2 => long.Parse(fraction, CultureInfo.InvariantCulture) * 10,
            _ => long.Parse(fraction[..3], CultureInfo.InvariantCulture),
        };
        return (minutes * 60_000) + (seconds * 1000) + ms;
    }

    private static string Clean(string words) => MultipleSpaces().Replace(words.Trim(), " ");

    private static IEnumerable<string> TrimBlankEdges(List<string> rows)
    {
        var first = rows.FindIndex(row => row.Length > 0);
        var last = rows.FindLastIndex(row => row.Length > 0);
        return first < 0 ? [] : rows[first..(last + 1)].Select(Clean);
    }

    // Long text is cut at the last line break before the limit.
    private static string? Cut(string text)
    {
        if (text.Length == 0)
        {
            return null;
        }

        if (text.Length <= MaxLength)
        {
            return text;
        }

        var cut = text.LastIndexOf('\n', MaxLength);
        return text[..(cut > 0 ? cut : MaxLength)];
    }

    [GeneratedRegex(@"^\[(?<m>[0-9]{1,3}):(?<s>[0-5][0-9])(?:[.:](?<f>[0-9]{1,3}))?\]")]
    private static partial Regex TimeTag();

    [GeneratedRegex(@"^\[offset:\s*(?<ms>[+-]?[0-9]{1,7})\s*\]$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetTag();

    [GeneratedRegex(@"^\[[a-z#]+:[^\]]*\]$", RegexOptions.IgnoreCase)]
    private static partial Regex OtherTag();

    [GeneratedRegex(@"<[0-9]{1,3}:[0-5][0-9](?:[.:][0-9]{1,3})?>")]
    private static partial Regex WordTime();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultipleSpaces();
}
