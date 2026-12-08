// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: CleanDateTimeParser, CleanStringParser, and their expression tables merged into one static class; the 3D rules and the trailer/sample suffix pattern are not carried over (extras are detected before cleaning, and the pattern cut "The DNA Sample" to "The DNA"), 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Video/CleanDateTimeParser.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Video/CleanStringParser.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Common/NamingOptions.cs @ 83d0d0e

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Cleans a file or folder name into a title and a year: <c>Arrival.2016.2160p.Blu-Ray.HEVC</c> becomes
/// <c>Arrival</c>, 2016. Pure string work, no file system.
/// </summary>
internal static class NameCleaner
{
    private static readonly Regex[] _cleanDateTimeRegexes =
    [
        NamingRegex.Create(@"(.+[^_\,\.\(\)\[\]\-])[_\.\(\)\[\]\-](19[0-9]{2}|20[0-9]{2})(?![0-9]+|\W[0-9]{2}\W[0-9]{2})([ _\,\.\(\)\[\]\-][^0-9]|).*(19[0-9]{2}|20[0-9]{2})*"),
        NamingRegex.Create(@"(.+[^_\,\.\(\)\[\]\-])[ _\.\(\)\[\]\-]+(19[0-9]{2}|20[0-9]{2})(?![0-9]+|\W[0-9]{2}\W[0-9]{2})([ _\,\.\(\)\[\]\-][^0-9]|).*(19[0-9]{2}|20[0-9]{2})*"),
    ];

    // "1962 - Dr. No": a year in front of a dash, the form some film folders use (GAPS #135).
    private static readonly Regex _leadingYearRegex = NamingRegex.Create(@"^\s*(?<year>19[0-9]{2}|20[0-9]{2})\s+-\s+(?<title>.+?)\s*$");

    private static readonly Regex[] _cleanStringRegexes =
    [
        NamingRegex.Create(@"^\s*(?<cleaned>.+?)[ _\,\.\(\)\[\]\-](3d|sbs|tab|hsbs|htab|mvc|HDR|HDC|UHD|UltraHD|4k|ac3|dts|custom|dc|divx|divx5|dsr|dsrip|dutch|dvd|dvdrip|dvdscr|dvdscreener|screener|dvdivx|cam|fragment|fs|hdtv|hdrip|hdtvrip|internal|limited|multi|subs|ntsc|ogg|ogm|pal|pdtv|proper|repack|rerip|retail|cd[1-9]|r5|bd5|bd|se|svcd|swedish|german|read.nfo|nfofix|unrated|ws|web-dl|telesync|ts|telecine|tc|brrip|bdrip|480p|480i|576p|576i|720p|720i|1080p|1080i|2160p|hrhd|hrhdtv|hddvd|bluray|blu-ray|x264|x265|h264|h265|xvid|xvidvd|xxx|www.www|AAC|DTS)(?=[ _\,\.\(\)\[\]\-]|$)"),
        NamingRegex.Create(@"^\s*(?<cleaned>.+?)((\s*\[[^\]]+\]\s*)+)(\.[^\s]+)?$"),
        NamingRegex.Create(@"^\s*(?<cleaned>.+?)\WE[0-9]+(-|~)E?[0-9]+(\W|$)"),
        NamingRegex.Create(@"^\s*\[[^\]]+\](?!\.\w+$)\s*(?<cleaned>.+)"),
        NamingRegex.Create(@"^\s*(?<cleaned>.+?)\s+-\s+[0-9]+\s*$"),
    ];

    /// <summary>Cleans a name the way a movie name is read: year first, then release tags.</summary>
    /// <param name="name">The file name without extension, or the folder name.</param>
    /// <returns>The cleaned title and the year, if the name had one.</returns>
    public static NameAndYear Clean(string name)
    {
        var (cleaned, year) = CleanDateTime(name);
        return TryCleanString(cleaned, out var newName) ? new NameAndYear(newName, year) : new NameAndYear(cleaned, year);
    }

    /// <summary>Splits a trailing year off a name (<c>300 (2006)</c>, <c>Drug War 2013</c>).</summary>
    /// <param name="name">The name to split.</param>
    /// <returns>The name before the year and the year, or the unchanged name and <c>null</c> when it has no year.</returns>
    public static NameAndYear CleanDateTime(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        // Both year forms require one of these ASCII prefixes. Movie parsing cleans each grouping folder, so
        // reject names without either prefix before searching every position with the date expressions.
        if (name.Length > NamingRegex.MaxInputLength
            || (!name.Contains("19", StringComparison.Ordinal) && !name.Contains("20", StringComparison.Ordinal)))
        {
            return new NameAndYear(name, null);
        }

        if (NamingRegex.TryMatch(_leadingYearRegex, name) is { } leading
            && int.TryParse(leading.Groups["year"].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var leadingYear))
        {
            return new NameAndYear(leading.Groups["title"].Value, leadingYear);
        }

        foreach (var regex in _cleanDateTimeRegexes)
        {
            var match = NamingRegex.TryMatch(regex, name);
            if (match is not null
                && match.Groups.Count == 5
                && match.Groups[1].Success
                && match.Groups[2].Success
                && int.TryParse(match.Groups[2].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            {
                return new NameAndYear(match.Groups[1].Value.TrimEnd(), year);
            }
        }

        return new NameAndYear(name, null);
    }

    /// <summary>Removes release tags (<c>1080p</c>, <c>BluRay</c>, <c>[Group]</c>, <c>-trailer</c>) from a name.</summary>
    /// <param name="name">The name to clean.</param>
    /// <param name="cleaned">The cleaned name when something was removed; otherwise an empty string.</param>
    /// <returns><c>true</c> when at least one expression removed something.</returns>
    public static bool TryCleanString(string? name, out string cleaned)
    {
        if (string.IsNullOrEmpty(name))
        {
            cleaned = string.Empty;
            return false;
        }

        // Apply the expressions one after the other, each on the result of the last.
        var any = false;
        foreach (var regex in _cleanStringRegexes)
        {
            if (NamingRegex.TryMatch(regex, name) is { } match && match.Groups.TryGetValue("cleaned", out var group))
            {
                name = group.Value.Trim();
                any = true;
            }
        }

        cleaned = any ? name : string.Empty;
        return any;
    }
}
