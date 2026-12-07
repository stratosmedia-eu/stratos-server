// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: static and pure, returns null instead of a Success flag, DateOnly for daily shows, a daily date only counts when it parses, 2026-10-11; digits that are a year or season 0 are not season and episode, 2026-10-16; an episode number above 9999 is no episode (a CRC read as a number, GAPS #38), 2026-10-16.
// Derived from: jellyfin/Emby.Naming/TV/EpisodePathParser.cs @ 83d0d0e

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Finds season, episode, and (when the file name carries it) the series name in a path such as
/// <c>Show/Season 1/Show - S01E02 - Title.mkv</c>, using the expressions in <see cref="EpisodePatterns"/>.
/// </summary>
internal static class EpisodePathParser
{
    private const int MinPlausibleYear = 1900;
    private const int MaxPlausibleYear = 2099;
    private const int MaxPlausibleEpisode = 9999;

    /// <summary>
    /// Parses a path. The first matching expression wins; the filters narrow which expressions are tried.
    /// </summary>
    /// <param name="path">The path to parse, with <c>/</c> separators (relative or absolute).</param>
    /// <param name="isDirectory">Whether the path is a folder, whose name then stands in for the file name.</param>
    /// <param name="isNamed">When set, only expressions with (or without) named groups are tried.</param>
    /// <param name="isOptimistic">When set, only optimistic (or only careful) expressions are tried.</param>
    /// <param name="supportsAbsoluteNumbers">When set, only expressions that do (or do not) accept absolute episode numbers are tried.</param>
    /// <param name="fillExtendedInfo">Whether to look further for the series name and the last episode of a multi-episode file.</param>
    /// <param name="ignoredYears">
    /// Years the path is known to carry (the folder's <c>(2003)</c>). Digits equal to one are never cut into season and
    /// episode, besides every number from 1900 to 2099, which is a year too (GAPS #50).
    /// </param>
    /// <returns>What was found, or <c>null</c> when no expression recognised an episode.</returns>
    public static ParsedEpisodePath? Parse(
        string path,
        bool isDirectory,
        bool? isNamed = null,
        bool? isOptimistic = null,
        bool? supportsAbsoluteNumbers = null,
        bool fillExtendedInfo = true,
        IReadOnlyCollection<int>? ignoredYears = null)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Some expressions need a file extension to anchor on; a folder has none.
        if (isDirectory)
        {
            path += ".mp4";
        }

        RawMatch? result = null;
        foreach (var expression in EpisodePatterns.Expressions)
        {
            if ((supportsAbsoluteNumbers.HasValue && expression.SupportsAbsoluteEpisodeNumbers != supportsAbsoluteNumbers.Value)
                || (isNamed.HasValue && expression.IsNamed != isNamed.Value)
                || (isOptimistic.HasValue && expression.IsOptimistic != isOptimistic.Value))
            {
                continue;
            }

            result = Parse(path, expression, ignoredYears);
            if (result is not null)
            {
                break;
            }
        }

        if (result is null)
        {
            return null;
        }

        var raw = result.Value;
        if (fillExtendedInfo)
        {
            raw = FillAdditional(path, raw);
            if (!string.IsNullOrEmpty(raw.SeriesName))
            {
                raw = raw with { SeriesName = raw.SeriesName.Trim().Trim('_', '.', '-').Trim() };
            }
        }

        return new ParsedEpisodePath(raw.SeriesName, raw.SeasonNumber, raw.EpisodeNumber, raw.EndingEpisodeNumber, raw.Date);
    }

    private static RawMatch? Parse(string name, EpisodeExpression expression, IReadOnlyCollection<int>? ignoredYears, bool guardDigits = true)
    {
        // wmc naming: underscores stand for dashes in a date
        if (expression.IsByDate)
        {
            name = name.Replace('_', '-');
        }

        var match = NamingRegex.TryMatch(expression.Regex, name);

        // (Full)(Season)(Episode)(Extension)
        if (match is null || match.Groups.Count < 3)
        {
            return null;
        }

        RawMatch result;
        if (expression.IsByDate)
        {
            if (!TryParseDate(match.Groups[0].ValueSpan, expression.DateTimeFormats, out var date))
            {
                return null;
            }

            result = new RawMatch(null, null, null, null, date);
        }
        else if (expression.IsNamed)
        {
            int? season = TryInt(match.Groups["seasonnumber"].ValueSpan);
            int? episode = TryInt(match.Groups["epnumber"].ValueSpan);
            int? ending = null;

            var endingGroup = match.Groups["endingepnumber"];
            if (endingGroup.Success)
            {
                // Only counts when the number is not followed by more digits or a 'p'/'i' (a pixel resolution), so
                // "series-s09e14-1080p.mkv" is not read as a multi-episode from E14 to E108.
                var nextIndex = endingGroup.Index + endingGroup.Length;
                if (nextIndex >= name.Length || !"0123456789iIpP".Contains(name[nextIndex], StringComparison.Ordinal))
                {
                    // A range cannot end before it starts: a lower number belongs to the episode title.
                    var number = TryInt(endingGroup.ValueSpan);
                    if (number >= episode)
                    {
                        ending = number;
                    }
                }
            }

            result = new RawMatch(match.Groups["seriesname"].Value, season, episode, ending, null);
        }
        else
        {
            result = new RawMatch(null, TryInt(match.Groups[1].ValueSpan), TryInt(match.Groups[2].ValueSpan), null, null);
        }

        if (!result.IsByDate && result.EpisodeNumber is null)
        {
            return null;
        }

        // No series has 10,000 episodes: a number that long is a checksum or an id read as a number.
        if (result.EpisodeNumber > MaxPlausibleEpisode || result.EndingEpisodeNumber > MaxPlausibleEpisode)
        {
            return null;
        }

        // "2003" is a year, not season 20 episode 3, and "027" or "300" are not season 0 episode 27 or season 3 episode
        // 0 (specials are written out: S00E27, S03E00). Only expressions that cut one run of digits in two are
        // affected (GAPS #50). FillAdditional skips the check: it only borrows the series name from such a match.
        if (expression.ReadsSeasonFromDigits && guardDigits && IsNotSeasonAndEpisode(match, result.SeasonNumber, result.EpisodeNumber, ignoredYears))
        {
            return null;
        }

        // Season 200 through 1927 or above 2500 is an error unless the show uses false season numbers on purpose.
        // It stops "Series Special (1920x1080).mkv" from being season 1920 episode 1080.
        if (result.SeasonNumber is (>= 200 and < 1928) or > 2500)
        {
            return null;
        }

        return result;
    }

    private static RawMatch FillAdditional(string path, RawMatch info)
    {
        var expressions = EpisodePatterns.MultipleEpisodeExpressions.Where(i => i.IsNamed).ToList();
        if (string.IsNullOrEmpty(info.SeriesName))
        {
            expressions.InsertRange(0, EpisodePatterns.Expressions.Where(i => i.IsNamed));
        }

        foreach (var expression in expressions)
        {
            if (Parse(path, expression, null, guardDigits: false) is not { } found)
            {
                continue;
            }

            if (string.IsNullOrEmpty(info.SeriesName))
            {
                info = info with { SeriesName = found.SeriesName };
            }

            if (info.EndingEpisodeNumber is null && found.EndingEpisodeNumber >= info.EpisodeNumber)
            {
                info = info with { EndingEpisodeNumber = found.EndingEpisodeNumber };
            }

            if (!string.IsNullOrEmpty(info.SeriesName) && (info.EpisodeNumber is null || info.EndingEpisodeNumber is not null))
            {
                break;
            }
        }

        return info;
    }

    private static bool IsNotSeasonAndEpisode(Match match, int? season, int? episode, IReadOnlyCollection<int>? ignoredYears)
    {
        if (season == 0 || episode == 0)
        {
            return true;
        }

        var seasonDigits = match.Groups["seasonnumber"].ValueSpan;
        var episodeText = match.Groups["epnumber"].ValueSpan;
        var episodeDigits = 0;
        while (episodeDigits < episodeText.Length && char.IsAsciiDigit(episodeText[episodeDigits]))
        {
            episodeDigits++;
        }

        if (seasonDigits.Length + episodeDigits != 4
            || !int.TryParse(string.Concat(seasonDigits, episodeText[..episodeDigits]), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        return number is >= MinPlausibleYear and <= MaxPlausibleYear || ignoredYears?.Contains(number) == true;
    }

    private static bool TryParseDate(ReadOnlySpan<char> text, IReadOnlyList<string> formats, out DateOnly date)
    {
        return DateOnly.TryParseExact(text, [.. formats], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static int? TryInt(ReadOnlySpan<char> text)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private readonly record struct RawMatch(string? SeriesName, int? SeasonNumber, int? EpisodeNumber, int? EndingEpisodeNumber, DateOnly? Date)
    {
        public bool IsByDate => Date is not null;
    }
}
