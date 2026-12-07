// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: returns the season number or null instead of a result object, folder names taken from '/' paths without the file system, unused helper dropped; a parent folder whose name cleans to nothing no longer throws (SEC-03.0), 2026-10-11; GetEmbeddedSeasonNumber added for "Show Season 2 [Ep 028 - 053]" (GAPS #51), OVA, OAD and ONA folders are season 0 like Specials (GAPS #38), 2026-10-16.
// Derived from: jellyfin/Emby.Naming/TV/SeasonPathParser.cs @ 83d0d0e

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>Reads the season number from the name of a season folder (<c>Season 1</c>, <c>Staffel 02</c>, <c>S03</c>, <c>Specials</c>).</summary>
internal static partial class SeasonFolderParser
{
    private const string SeasonKeywordPattern =
        @"시즌|シーズン|сезон" +
        @"|season|sæson|saison|staffel|series|stagione|säsong|seizoen|seasong" +
        @"|sezon|sezona|sezóna|sezonul|série|séria|serie|seria|temporada|kausi";

    // The season words that are not also ordinary words of a title ("Series", "Serie", "Seria" are left out).
    private const string EmbeddedKeywordPattern =
        @"시즌|シーズン|сезон|season|sæson|saison|staffel|stagione|säsong|seizoen|sezon|temporada|kausi";

    // Folders whose files are season 0: "Specials", "Extras", and the anime kinds of extra episode (GAPS #38).
    private static readonly HashSet<string> _specialFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "specials", "extras", "ova", "ovas", "oad", "oads", "ona", "onas",
    };

    private static readonly Regex _cleanNameRegex = new(@"[ ._\-\[\]]", RegexOptions.Compiled, TimeSpan.FromSeconds(2));

    /// <summary>
    /// Gets the season number of a folder.
    /// </summary>
    /// <param name="path">The folder path; only its last segment is read.</param>
    /// <param name="parentPath">The path of the folder's parent, so a name that repeats it (<c>Stargate SG-1 Season 1</c> in <c>Stargate SG-1</c>) is read without the repeat; or <c>null</c>.</param>
    /// <param name="supportSpecialAliases">Whether <c>Specials</c>, <c>Extras</c>, <c>OVA</c>, <c>OAD</c> and <c>ONA</c> (and their plurals) mean season 0 (a TV library); off in a mixed library.</param>
    /// <param name="supportNumericSeasonFolders">Whether a folder named just <c>2</c> is season 2 (a TV library); off in a mixed library.</param>
    /// <returns>The season number, or <c>null</c> when the folder is not a season folder.</returns>
    public static int? GetSeasonNumber(string path, string? parentPath, bool supportSpecialAliases, bool supportNumericSeasonFolders)
    {
        ArgumentNullException.ThrowIfNull(path);

        var fileName = LastSegment(path);
        var parentFolderName = parentPath is null ? null : LastSegment(parentPath);

        var seasonPrefixMatch = SeasonPrefix().Match(fileName);
        if (seasonPrefixMatch.Success
            && int.TryParse(seasonPrefixMatch.Groups[1].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var val))
        {
            return val;
        }

        var filename = _cleanNameRegex.Replace(fileName, string.Empty);

        if (parentFolderName is not null)
        {
            // A parent named only "-", "_" or "[]" cleans to nothing, and string.Replace throws on an empty value.
            var cleanParent = _cleanNameRegex.Replace(parentFolderName, string.Empty);
            if (cleanParent.Length > 0)
            {
                filename = filename.Replace(cleanParent, string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }

        if (supportSpecialAliases && _specialFolderNames.Contains(filename))
        {
            return 0;
        }

        if (supportNumericSeasonFolders
            && int.TryParse(filename, NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
        {
            return val;
        }

        var isMixedLibrary = !supportNumericSeasonFolders && !supportSpecialAliases;
        var preMatch = ProcessPre().Match(filename);
        if (preMatch.Success)
        {
            return isMixedLibrary && !SeasonKeyword().IsMatch(fileName) ? null : NumberOf(preMatch);
        }

        var postMatch = ProcessPost().Match(filename);
        return postMatch.Success && isMixedLibrary && !SeasonKeyword().IsMatch(fileName) ? null : NumberOf(postMatch);
    }

    /// <summary>
    /// Gets the season number from a folder name that carries it somewhere in the middle (<c>Naruto Season 1 [Ep 001 - 027]</c>,
    /// <c>Show - 2nd Season (BD)</c>), where <see cref="GetSeasonNumber"/> wants the keyword at the start.
    /// </summary>
    /// <param name="path">The folder path; only its last segment is read.</param>
    /// <returns>The season number, or <c>null</c> when the name has no season keyword followed by (or preceded by an ordinal) a number.</returns>
    /// <remarks>
    /// Only the unambiguous season words count (not <c>series</c> or <c>serie</c>, which are ordinary words in a title), and
    /// the keyword must start a word, so <c>Seasoned 2</c> is no season. Both expressions are linear in the length of the name.
    /// </remarks>
    public static int? GetEmbeddedSeasonNumber(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var name = LastSegment(path);
        var match = NamingRegex.TryMatch(EmbeddedAfterKeyword(), name) ?? NamingRegex.TryMatch(EmbeddedOrdinalBeforeKeyword(), name);
        return match is not null
            && int.TryParse(match.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private static string LastSegment(string path)
    {
        var trimmed = path.TrimEnd('/');
        return trimmed[(trimmed.LastIndexOf('/') + 1)..];
    }

    private static int? NumberOf(Match match)
    {
        var group = match.Groups["seasonnumber"];
        return group.Success && int.TryParse(group.ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    // "3.Staffel", "3rd season"
    [GeneratedRegex(@"^\s*((?<seasonnumber>(?>\d+))(?:st|nd|rd|th|\.)*(?!\s*[Ee]\d+))\s*(?:" + SeasonKeywordPattern + @")\s*(?<rightpart>.*)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ProcessPre();

    // "Season 1", "Staffel02", "Season 7 (2016)"
    [GeneratedRegex(@"^\s*(?:" + SeasonKeywordPattern + @")\s*(?<seasonnumber>\d+?)(?=\d{3,4}p|[^\d]|$)(?!\s*[Ee]\d)(?<rightpart>.*)$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ProcessPost();

    // "S01", "The.Show.S04.PDTV" (but not "S01E02")
    [GeneratedRegex(@"[sS](\d{1,4})(?!\d|[eE]\d)(?=\.|_|-|\[|\]|\s|$)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SeasonPrefix();

    [GeneratedRegex(SeasonKeywordPattern, RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SeasonKeyword();

    // "Naruto Season 1 [Ep 001 - 027]", "Show - Staffel 02"
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:" + EmbeddedKeywordPattern + @")[\s._\-]*(?<n>\d{1,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex EmbeddedAfterKeyword();

    // "Show - 2nd Season", "Show 3.Staffel"
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?<n>\d{1,3})(?:st|nd|rd|th)?[\s._\-]*(?:" + EmbeddedKeywordPattern + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex EmbeddedOrdinalBeforeKeyword();
}
