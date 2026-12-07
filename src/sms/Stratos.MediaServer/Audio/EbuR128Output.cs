// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Core.Audio;

namespace Stratos.MediaServer.Audio;

/// <summary>Reads the summary that FFmpeg's <c>ebur128</c> filter writes at the end of a run.</summary>
internal static partial class EbuR128Output
{
    /// <summary>Parses the summary block.</summary>
    /// <param name="text">FFmpeg's error output (its tail).</param>
    /// <param name="durationMs">The measured length, for the result.</param>
    /// <returns>The measurement, or <c>null</c> when the summary or its integrated loudness is missing.</returns>
    public static LoudnessMeasurement? Parse(string text, long durationMs)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Only the part after the last "Summary:" counts: the per-frame lines, if any, have an "I:" too.
        var summary = text[(text.LastIndexOf("Summary:", StringComparison.Ordinal) is var at and >= 0 ? at : 0)..];
        if (Number(Integrated().Match(summary)) is not { } integrated)
        {
            return null;
        }

        return new LoudnessMeasurement(integrated, Number(Range().Match(summary)) ?? 0, Number(Peak().Match(summary)), durationMs);
    }

    private static double? Number(Match match) =>
        match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    [GeneratedRegex(@"\bI:\s+(-?\d+(?:\.\d+)?)\s+LUFS")]
    private static partial Regex Integrated();

    [GeneratedRegex(@"\bLRA:\s+(-?\d+(?:\.\d+)?)\s+LU\b")]
    private static partial Regex Range();

    [GeneratedRegex(@"\bPeak:\s+(-?\d+(?:\.\d+)?)\s+dBFS")]
    private static partial Regex Peak();
}
