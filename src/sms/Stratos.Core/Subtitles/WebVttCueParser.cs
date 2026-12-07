// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.Core.Subtitles;

/// <summary>A cue of a subtitle track, in milliseconds.</summary>
/// <param name="StartMs">When the cue appears.</param>
/// <param name="EndMs">When the cue disappears.</param>
/// <param name="Text">The text with <c>\n</c> line breaks; inline tags are kept.</param>
public readonly record struct SubtitleCue(long StartMs, long EndMs, string Text);

/// <summary>Reads the cues of a WebVTT document (the one text form <see cref="ISubtitleService"/> always makes).</summary>
/// <remarks>
/// Cue order is kept. Cue identifiers, cue settings (<c>align:</c>, <c>position:</c>) and the <c>NOTE</c>, <c>STYLE</c> and
/// <c>REGION</c> blocks are dropped; a block without a readable time line is skipped. Times may be <c>mm:ss.mmm</c> or
/// <c>hh:mm:ss.mmm</c>, with a dot or a comma before the milliseconds.
/// </remarks>
public static class WebVttCueParser
{
    /// <summary>Parses the cues.</summary>
    /// <param name="webVtt">The WebVTT text.</param>
    /// <returns>The cues, in order; empty for an empty track.</returns>
    public static IReadOnlyList<SubtitleCue> Parse(string webVtt)
    {
        ArgumentNullException.ThrowIfNull(webVtt);
        var cues = new List<SubtitleCue>();
        var lines = webVtt.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var i = 0;
        while (i < lines.Length)
        {
            if (lines[i].Length == 0)
            {
                i++;
                continue;
            }

            var block = new List<string>();
            while (i < lines.Length && lines[i].Length > 0)
            {
                block.Add(lines[i++]);
            }

            var timeLine = block.FindIndex(line => line.Contains("-->", StringComparison.Ordinal));
            if (timeLine < 0 || !TryParseTimes(block[timeLine], out var start, out var end))
            {
                continue;
            }

            cues.Add(new SubtitleCue(start, end, string.Join('\n', block.Skip(timeLine + 1))));
        }

        return cues;
    }

    private static bool TryParseTimes(string line, out long start, out long end)
    {
        end = 0;
        var arrow = line.IndexOf("-->", StringComparison.Ordinal);
        var right = line[(arrow + 3)..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return TryParseTime(line[..arrow].Trim(), out start) && right.Length > 0 && TryParseTime(right[0], out end);
    }

    private static bool TryParseTime(string text, out long ms)
    {
        ms = 0;
        var parts = text.Replace(',', '.').Split(':');
        if (parts.Length is < 2 or > 3)
        {
            return false;
        }

        var secondsParts = parts[^1].Split('.');
        if (secondsParts.Length > 2
            || !int.TryParse(secondsParts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || !int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
        {
            return false;
        }

        var millis = 0;
        if (secondsParts.Length == 2 && !int.TryParse((secondsParts[1] + "00")[..3], NumberStyles.None, CultureInfo.InvariantCulture, out millis))
        {
            return false;
        }

        var hours = 0;
        if (parts.Length == 3 && !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours))
        {
            return false;
        }

        ms = ((((hours * 60L) + minutes) * 60) + seconds) * 1000 + millis;
        return true;
    }
}
