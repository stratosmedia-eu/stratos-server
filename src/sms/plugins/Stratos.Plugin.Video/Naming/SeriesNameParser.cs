// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: SeriesPathParser and SeriesResolver merged into one static parser returning a record, 2026-10-11; a dot before a space stays ("Kaiju No. 8", GAPS #38), 2026-10-16.
// Derived from: jellyfin/Emby.Naming/TV/SeriesPathParser.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/TV/SeriesResolver.cs @ 83d0d0e

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Reads a series name from a series folder name: <c>The Show (2019)</c>, <c>The.Show.S01.1080p.WEB-DL</c>,
/// <c>The Show Season 10</c>.
/// </summary>
internal static partial class SeriesNameParser
{
    /// <summary>Parses the name of a series folder.</summary>
    /// <param name="path">The folder path; the last segment is the folder name.</param>
    /// <returns>The series name and year, with release tags removed and dots and underscores read as spaces.</returns>
    public static ParsedSeriesName Parse(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var trimmed = path.TrimEnd('/');
        var seriesName = trimmed[(trimmed.LastIndexOf('/') + 1)..];

        // A title with a year first, so a numeric title like "1883 (2021)" is not read as a season. A year at the end with
        // one bracket missing ("Long Way Up 2020)", "Long Way Up (2020") is read the same way (GAPS 131).
        if (seriesName.Length > 0
            && (NamingRegex.TryMatch(TitleWithYearRegex(), seriesName) ?? NamingRegex.TryMatch(BrokenTitleWithYearRegex(), seriesName)) is { } titleWithYear)
        {
            return new ParsedSeriesName(
                titleWithYear.Groups["title"].Value.Trim(),
                int.Parse(titleWithYear.Groups["year"].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture));
        }

        var fromExpression = ParseWithExpressions(path);
        if (!string.IsNullOrEmpty(fromExpression))
        {
            seriesName = fromExpression;
        }

        if (seriesName.Length > 0)
        {
            seriesName = SeriesNameRegex().Replace(seriesName, " ").Trim();
        }

        return new ParsedSeriesName(seriesName, null);
    }

    /// <summary>
    /// Tells whether a folder name has a series name in front of its season marker (<c>The.Show.S01</c>, but not
    /// <c>Season 1</c> or <c>S01</c>), which separates a release folder from a plain season folder.
    /// </summary>
    /// <param name="folderName">The folder name.</param>
    /// <returns><c>true</c> when a series name precedes the season.</returns>
    public static bool HasSeriesNameBeforeSeason(string folderName)
    {
        ArgumentNullException.ThrowIfNull(folderName);
        return !string.IsNullOrEmpty(ParseWithExpressions(folderName));
    }

    private static string? ParseWithExpressions(string path)
    {
        foreach (var expression in EpisodePatterns.Expressions)
        {
            // Optimistic expressions (bare numbers, "01.blah") are for episodes and give false series names on
            // release folders like "Silo.S03.1080p.WEB-DL" (reading "264" as S02E64), so skip them here.
            if (expression.IsOptimistic || !expression.IsNamed)
            {
                continue;
            }

            var match = NamingRegex.TryMatch(expression.Regex, path);
            if (match is null || match.Groups.Count < 3)
            {
                continue;
            }

            // Reject implausible season numbers (resolutions like 1280x720 read as S1280E720), as the episode parser does.
            var seasonGroup = match.Groups["seasonnumber"];
            if (seasonGroup.Success
                && int.TryParse(seasonGroup.ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season)
                && season is (>= 200 and < 1928) or > 2500)
            {
                continue;
            }

            var name = match.Groups["seriesname"].Value;
            if (!string.IsNullOrEmpty(name) && !seasonGroup.ValueSpan.IsEmpty)
            {
                return name.Trim(' ', '_', '.', '-');
            }
        }

        return null;
    }

    // Dots and underscores between words become spaces, but "S.W.A.T." and "a.b" keep theirs, and so does a dot before a space ("Kaiju No. 8").
    [GeneratedRegex(@"(?<=[^\s\._]{2})[\._]+(?!\s)|[\._]+(?=[^\s\._]{2})", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SeriesNameRegex();

    [GeneratedRegex(@"(?<title>.+?)\s*\((?<year>[0-9]{4})\)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TitleWithYearRegex();

    // A year at the end of the name with one bracket missing: "Title 2020)", "Title (2020". A bare number is not a year
    // ("Blade Runner 2049", "Space 1999" are titles).
    [GeneratedRegex(@"^(?<title>.+?)\s*(?:[\(\[](?<year>(?:19|20)[0-9]{2})|(?<year>(?:19|20)[0-9]{2})[\)\]])$", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex BrokenTitleWithYearRegex();
}
