// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.MediaServer.Intro;

/// <summary>Reads what <c>fpcalc -raw</c> prints: <c>DURATION=…</c> and <c>FINGERPRINT=n,n,n</c> lines.</summary>
internal static class FpcalcOutput
{
    /// <summary>Parses the standard output of <c>fpcalc -raw</c>.</summary>
    /// <param name="text">The output.</param>
    /// <returns>The fingerprint, or <c>null</c> when a line is missing or malformed. A value may be printed signed or unsigned.</returns>
    public static Fingerprint? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        double? duration = null;
        List<uint>? points = null;
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("DURATION=", StringComparison.Ordinal))
            {
                if (!double.TryParse(line.AsSpan("DURATION=".Length), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                {
                    return null;
                }

                duration = seconds;
            }
            else if (line.StartsWith("FINGERPRINT=", StringComparison.Ordinal))
            {
                points = [];
                foreach (var part in line["FINGERPRINT=".Length..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!long.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) || value < int.MinValue || value > uint.MaxValue)
                    {
                        return null;
                    }

                    points.Add(unchecked((uint)value));
                }
            }
        }

        return duration is { } length && points is { Count: > 0 } ? new Fingerprint(points, length) : null;
    }
}
