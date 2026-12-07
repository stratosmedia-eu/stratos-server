// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Turns the path of a television episode file into a <see cref="ParsedTvEpisode"/> by combining the folder
/// layout (<c>Series/Season 01/…</c>) with what the file name says. Pure: it only reads the string.
/// </summary>
internal static partial class TvPathParser
{
    /// <summary>Parses an episode path.</summary>
    /// <param name="relativePath">The path relative to the library root, with <c>/</c> separators: <c>Show (2019)/Season 4/Show - S04E03.mkv</c>.</param>
    /// <returns>
    /// What the path says, or <c>null</c> when it is not an episode: not a video file, an extra or sample, or no
    /// episode number (or air date) to be found.
    /// </returns>
    /// <remarks>
    /// The series folder is the nearest folder above the file that is not a season (or disc) folder; the folders above it
    /// are grouping folders (<c>Animated/Batman TAS/Season 1/…</c>, ORG-01), returned in <see cref="ParsedTvEpisode.GroupFolders"/>,
    /// and an id tag on one is ignored. With only season folders above the file there is no series folder (<c>Season 1/S01E02.mkv</c>).
    /// A season in the file name wins over the season folder. A folder named <c>Specials</c> or <c>Extras</c> is season 0. A season folder may carry text around the season
    /// (<c>Naruto Season 1 [Ep 001 - 027]</c>); a file inside one with nothing but a number in its name is that season's episode;
    /// a file under an extras folder (<c>BONUS</c>, <c>Featurettes</c>, …) at any depth is no episode (GAPS #51). A marker word
    /// (<c>Show - OVA 01</c>, <c>SP01</c>) makes season 0; <c>Show Movie 3</c> and an absolute <c>Show 0</c> are no episodes (GAPS #38).
    /// </remarks>
    public static ParsedTvEpisode? Parse(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0
            || !VideoFileTypes.IsVideoFile(segments[^1])
            || ExtraDetector.Detect(relativePath, isDirectory: false, extrasFolderIsSpecials: true) is not null
            || IsInExtrasFolder(segments))
        {
            return null;
        }

        // Id tags are read from the series folder; they are cut out of every segment so their digits cannot be read as numbers.
        var tagged = segments.Select(NameTags.Extract).ToArray();
        var cleanedPath = string.Join('/', tagged.Select(t => t.Name));
        if (segments.Length == 1)
        {
            cleanedPath = "/" + cleanedPath;
        }

        // The series is the nearest folder that is not a season folder; folders above it only group ("Animated/Batman TAS/Season 1/…").
        var seriesIndex = FindSeriesFolder(tagged, segments.Length, allowNumericSeason: !HasSeasonAndEpisode(tagged[^1].Name));
        var hasSeriesFolder = seriesIndex >= 0;

        // "Show - OVA 01", "Show - SP01": a marker word makes it special number 1 of season 0 (GAPS #38). Only under a
        // series folder (a bare "Hellsing OVA 1.mkv" could be a film), and never when the name spells out a season.
        ParsedEpisodePath? episode = hasSeriesFolder && !HasSeasonAndEpisode(tagged[^1].Name) && SpecialEpisodeMarker.Find(tagged[^1].Name) is { } specialNumber
            ? new ParsedEpisodePath(null, 0, specialNumber, null, null)
            : EpisodePathParser.Parse(cleanedPath, isDirectory: false, ignoredYears: FolderNumbers(tagged));

        if (episode is null)
        {
            // A file with only a number in it ("One-Punch.Man.01.1080p.mkv") is read inside a season folder, which says it is an episode.
            if (hasSeriesFolder
                && FindSeasonFolder(tagged, segments.Length, seriesIndex, strict: true) is { } strictSeason
                && BareEpisodeNumber.Find(tagged[^1].Name) is { } bareNumber)
            {
                episode = new ParsedEpisodePath(null, strictSeason, bareNumber, null, null);
            }
            else
            {
                return null;
            }
        }

        var seasonNumber = episode.SeasonNumber ?? FindSeasonFolder(tagged, segments.Length, seriesIndex, strict: false);

        // "Show Season 2/05.mkv": a series folder that names its season gives it to files that carry none.
        if (seasonNumber is null && hasSeriesFolder)
        {
            seasonNumber = SeasonFolderParser.GetSeasonNumber(tagged[seriesIndex].Name, null, supportSpecialAliases: false, supportNumericSeasonFolders: false)
                ?? SeasonFolderParser.GetEmbeddedSeasonNumber(tagged[seriesIndex].Name);
        }

        // "Show Movie 3 - Title (2020).mkv" is a film, and an absolute "Show 0 (2021).mkv" is no episode 0 (GAPS #38).
        if (seasonNumber is null && episode.Date is null && (episode.EpisodeNumber == 0 || IsMovieNumber(tagged[^1].Name, episode.EpisodeNumber)))
        {
            return null;
        }

        ParsedSeriesName? series = null;
        if (hasSeriesFolder)
        {
            series = SeriesNameParser.Parse(tagged[seriesIndex].Name);
        }
        else if (!string.IsNullOrWhiteSpace(episode.SeriesName))
        {
            series = SeriesNameParser.Parse(episode.SeriesName);
        }

        var seriesName = series is { Name.Length: > 0 } ? series.Name : null;
        var ids = hasSeriesFolder ? tagged[seriesIndex].ExternalIds : tagged[^1].ExternalIds;

        return new ParsedTvEpisode(
            seriesName,
            series?.Year,
            ids,
            seasonNumber,
            episode.EpisodeNumber,
            episode.EndingEpisodeNumber,
            episode.Date,
            [.. tagged.Take(Math.Max(seriesIndex, 0)).Select(t => t.Name.Trim())]);
    }

    private const int MaxSeasonFolderDepth = 8;

    // "S01E02", "s1 e2", "1x02" in the file name: a season is spelled out, so a marker word is part of the title.
    private static bool HasSeasonAndEpisode(string fileName) =>
        NamingRegex.TryMatch(SeasonAndEpisode(), fileName) is not null;

    // "Movie 3", "Film 03", "Gekijouban 2": the number counts films, not episodes. Only the text outside brackets is looked at.
    private static bool IsMovieNumber(string fileName, int? episodeNumber)
    {
        if (episodeNumber is not { } number)
        {
            return false;
        }

        string? previous = null;
        foreach (var token in BareEpisodeNumber.Tokens(fileName))
        {
            if (previous is not null
                && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var tokenNumber)
                && tokenNumber == number)
            {
                return true;
            }

            previous = _movieWords.Contains(token) ? token : null;
        }

        return false;
    }

    private static readonly HashSet<string> _movieWords = new(StringComparer.OrdinalIgnoreCase) { "movie", "film", "gekijouban", "theatrical" };

    [GeneratedRegex(@"[Ss][0-9]{1,4}[ ._-]?[Ee][0-9]|(?<![0-9])[0-9]{1,2}[xX][0-9]{2}", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex SeasonAndEpisode();

    // The closest folder between the series folder and the file that names a season. Strict leaves out the folders that
    // are only a number ("2") or "Specials": a bare number in a file is read only where a season is spelled out.
    private static int? FindSeasonFolder(TaggedName[] tagged, int segmentCount, int seriesIndex, bool strict)
    {
        var hasSeriesFolder = seriesIndex >= 0;
        // Only the closest few folders count: a season folder is never thirty levels above its file, and a path of
        // thousands of folders must not cost thousands of expression runs.
        for (var i = segmentCount - 2; i >= Math.Max(hasSeriesFolder ? seriesIndex + 1 : 0, segmentCount - 1 - MaxSeasonFolderDepth); i--)
        {
            var parent = i > 0 ? tagged[i - 1].Name : null;
            var fromFolder = SeasonFolderParser.GetSeasonNumber(tagged[i].Name, parent, supportSpecialAliases: true, supportNumericSeasonFolders: !strict)
                ?? SeasonFolderParser.GetEmbeddedSeasonNumber(tagged[i].Name);
            if (fromFolder is { } season)
            {
                return season;
            }
        }

        return null;
    }

    // The nearest folder above the file that is not a season or disc folder, or -1 when every folder is a plain season
    // folder. A folder that names its series and season ("Show Season 2", "Show.S01.1080p") is a season level only
    // under a folder with that series name; elsewhere it is the series folder itself.
    private static int FindSeriesFolder(TaggedName[] tagged, int segmentCount, bool allowNumericSeason)
    {
        for (var i = segmentCount - 2; i >= 0; i--)
        {
            if (!IsSeasonLevel(tagged, i, allowNumericSeason))
            {
                return i;
            }
        }

        return segmentCount > 1 && !IsPlainSeasonFolder(tagged[0].Name) ? 0 : -1;
    }

    private static bool IsSeasonLevel(TaggedName[] tagged, int index, bool allowNumericSeason)
    {
        var name = tagged[index].Name;
        var parent = index > 0 ? tagged[index - 1].Name : null;
        if (NamingRegex.TryMatch(DiscFolder(), name) is not null || IsEpisodeFolder(tagged, index))
        {
            return true;
        }

        if (SeasonFolderParser.GetSeasonNumber(name, parent, supportSpecialAliases: true, supportNumericSeasonFolders: allowNumericSeason && index >= 1) is not null
            && !SeriesNameParser.HasSeriesNameBeforeSeason(name))
        {
            return true;
        }

        var named = SeasonFolderParser.GetSeasonNumber(name, null, supportSpecialAliases: false, supportNumericSeasonFolders: false) is not null
            || SeasonFolderParser.GetEmbeddedSeasonNumber(name) is not null;
        if (!named || parent is null)
        {
            return false;
        }

        var parentName = Fold(SeriesNameParser.Parse(parent).Name);
        return parentName.Length > 0 && Fold(name).StartsWith(parentName, StringComparison.Ordinal);
    }

    // A folder of one episode ("Show.S01E01.1080p.WEB/Show.S01E01.1080p.WEB.mkv"): its name carries an episode marker or
    // an air date, or equals the file name without the extension. It is a level below the series, like a season folder.
    private static bool IsEpisodeFolder(TaggedName[] tagged, int index)
    {
        var name = tagged[index].Name;
        var fileName = Path.GetFileNameWithoutExtension(tagged[^1].Name);
        return HasSeasonAndEpisode(name)
            || NamingRegex.TryMatch(AirDate(), name) is not null
            || (name.Length > 0 && string.Equals(Fold(name), Fold(fileName), StringComparison.Ordinal));
    }

    [GeneratedRegex(@"(?<![0-9])[0-9]{4}[-. ][0-9]{2}[-. ][0-9]{2}(?![0-9])", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex AirDate();

    // Letters and digits only, so "The.Wonder.Years" and "The Wonder Years" compare equal.
    private static string Fold(string text) =>
        string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    [GeneratedRegex(@"^(?:disc|disk|cd|dvd)[ ._-]?[0-9]{1,2}$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex DiscFolder();

    // Any folder below the series folder that is an extras folder ("Season 1/BONUS/clip.mkv"): the file is not an episode.
    private static bool IsInExtrasFolder(string[] segments)
    {
        for (var i = 1; i < segments.Length - 1; i++)
        {
            if (ExtraDetector.Detect(segments[i], isDirectory: true, extrasFolderIsSpecials: true) is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Four-digit numbers in the folders above the file ("2 Fast 2 Furious (2003)"): the year the file name repeats
    // ("2.Fast.2.Furious.2003.mkv") is no season and episode (GAPS #50).
    private static int[] FolderNumbers(TaggedName[] tagged) =>
        [.. tagged.SkipLast(1)
            .SelectMany(segment => FourDigits().Matches(segment.Name).Select(match => int.Parse(match.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture)))];

    [GeneratedRegex(@"(?<![0-9])[0-9]{4}(?![0-9])", RegexOptions.None, matchTimeoutMilliseconds: 250)]
    private static partial Regex FourDigits();

    // "Season 1", "Staffel 02", "S03": a season folder with no series name in it. Strict (keyword or S-prefix
    // only), so a series folder like "24" or "Specials" is never taken for a season.
    private static bool IsPlainSeasonFolder(string folderName)
    {
        return SeasonFolderParser.GetSeasonNumber(folderName, null, supportSpecialAliases: false, supportNumericSeasonFolders: false) is not null
            && !SeriesNameParser.HasSeriesNameBeforeSeason(folderName);
    }
}
