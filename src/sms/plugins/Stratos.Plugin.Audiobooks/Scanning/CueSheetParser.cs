// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Scanning;

/// <summary>
/// Reads the chapters of a cue sheet that describes one audio file (ABK-02.1). A cue sheet lists <c>TRACK</c> entries with a
/// <c>TITLE</c> and an <c>INDEX 01 mm:ss:ff</c> (frames are 1/75 s); each track runs to the start of the next, the last to the
/// end of the file. Text of any size is accepted but the result is bounded, and a malformed line is ignored, not an error.
/// </summary>
public static partial class CueSheetParser
{
    /// <summary>The most chapters kept.</summary>
    public const int MaxChapters = 1000;

    /// <summary>The longest chapter title kept.</summary>
    public const int MaxTitleLength = 500;

    /// <summary>Reads the chapters.</summary>
    /// <param name="cue">The cue sheet's text.</param>
    /// <param name="durationMs">The length of the audio file in milliseconds; the last chapter ends here.</param>
    /// <returns>The chapters in order; empty when the sheet lists no track with a start time.</returns>
    public static IReadOnlyList<BookChapter> Parse(string cue, long durationMs)
    {
        ArgumentNullException.ThrowIfNull(cue);
        var starts = new List<(string Title, long StartMs)>();
        string? title = null;
        var inTrack = false;
        foreach (var raw in cue.Split('\n'))
        {
            var line = raw.Trim();
            if (TrackLine().IsMatch(line))
            {
                inTrack = true;
                title = null;
            }
            else if (inTrack && TitleLine().Match(line) is { Success: true } titled)
            {
                title = Clean(titled.Groups[1].Value);
            }
            else if (inTrack && IndexLine().Match(line) is { Success: true } index && starts.Count < MaxChapters)
            {
                var ms = (long.Parse(index.Groups[1].Value, CultureInfo.InvariantCulture) * 60_000)
                    + (long.Parse(index.Groups[2].Value, CultureInfo.InvariantCulture) * 1000)
                    + (long.Parse(index.Groups[3].Value, CultureInfo.InvariantCulture) * 1000 / 75);
                starts.Add((title ?? string.Create(CultureInfo.InvariantCulture, $"Chapter {starts.Count + 1}"), ms));
                inTrack = false;
            }
        }

        var chapters = new List<BookChapter>(starts.Count);
        for (var i = 0; i < starts.Count; i++)
        {
            var end = i + 1 < starts.Count ? starts[i + 1].StartMs : durationMs;
            if (starts[i].StartMs >= end || starts[i].StartMs >= durationMs)
            {
                continue;
            }

            chapters.Add(new BookChapter(starts[i].Title, starts[i].StartMs, Math.Min(end, durationMs)));
        }

        return chapters;
    }

    private static string Clean(string value)
    {
        var text = value.Trim().Trim('"').Trim();
        return text.Length > MaxTitleLength ? text[..MaxTitleLength] : text;
    }

    [GeneratedRegex(@"^TRACK\s+[0-9]+\s+AUDIO\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrackLine();

    [GeneratedRegex(@"^TITLE\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TitleLine();

    [GeneratedRegex(@"^INDEX\s+01\s+([0-9]{1,4}):([0-5][0-9]):([0-6][0-9]|7[0-4])\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IndexLine();
}
