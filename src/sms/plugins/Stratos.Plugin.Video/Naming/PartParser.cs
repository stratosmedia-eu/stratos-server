// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: reads the part number of one name instead of stacking a list of files, letters a to d become 1 to 4, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Video/FileStackRule.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Video/StackResolver.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Common/NamingOptions.cs @ 83d0d0e

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Recognises one part of a movie that is split over several files (<c>Movie (2006) part1.mkv</c>,
/// <c>Movie - cd2.avi</c>, <c>Movie (Disc 01)</c>). Grouping the parts is the scanner's job; this reads one name.
/// </summary>
internal static class PartParser
{
    // The part marker must follow a closing bracket or a separator, and sit at the end of the name, so
    // "Harry Potter and the Deathly Hallows 1.mkv" (no "part", "cd", "disc") is not a part.
    private static readonly Regex[] _rules =
    [
        NamingRegex.Create(@"^(?<filename>.*?)(?:(?<=[\]\)\}])|[ _.-]+)[\(\[]?(?<parttype>cd|dvd|part|pt|dis[ck])[ _.-]*(?<number>[0-9]+)[\)\]]?(?:\.[^.]+)?$"),
        NamingRegex.Create(@"^(?<filename>.*?)(?:(?<=[\]\)\}])|[ _.-]+)[\(\[]?(?<parttype>cd|dvd|part|pt|dis[ck])[ _.-]*(?<number>[a-d])[\)\]]?(?:\.[^.]+)?$"),
    ];

    /// <summary>Reads the part number from a file or folder name.</summary>
    /// <param name="name">The last segment of the path, with its extension for a file.</param>
    /// <returns>The name without the part marker and the part number (1-based), or <c>null</c> when the name is not a part.</returns>
    public static ParsedPart? TryParse(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        foreach (var rule in _rules)
        {
            if (NamingRegex.TryMatch(rule, name) is not { } match)
            {
                continue;
            }

            var number = match.Groups["number"].Value;
            var partNumber = char.IsAsciiDigit(number[0])
                ? int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null
                : char.ToLowerInvariant(number[0]) - 'a' + 1;

            if (partNumber is not null)
            {
                return new ParsedPart(match.Groups["filename"].Value, partNumber.Value);
            }
        }

        return null;
    }
}

/// <summary>One part of a multi-file movie.</summary>
/// <param name="BaseName">The name without the part marker (<c>Bad Boys (2006)</c> for <c>Bad Boys (2006) part1.mkv</c>).</param>
/// <param name="Number">The part number, starting at 1.</param>
internal sealed record ParsedPart(string BaseName, int Number);
