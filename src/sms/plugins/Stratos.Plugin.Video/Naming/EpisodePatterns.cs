// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: expression tables lifted out of NamingOptions into static, immutable data; five expressions rewritten so hostile names cannot backtrack catastrophically (SEC-03.0), 2026-10-11; the fansub "[Group] Name - 01" expression takes title punctuation (' ! ; . , & : +), a version (01v2) and a range (01-02), "Name - 01v2" takes a version, "Name - 105 - Title" is an absolute number, and the bracketed number of the anime expression has at most four digits, so a CRC like [76531556] is none (GAPS #38), 2026-10-16.
// Derived from: jellyfin/Emby.Naming/Common/NamingOptions.cs @ 83d0d0e

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// The regular expressions that recognise a television episode in a path. The order matters: the first
/// expression that matches wins, so the specific ones come before the optimistic ones. Paths use <c>/</c>.
/// </summary>
internal static class EpisodePatterns
{
    /// <summary>Gets the expressions tried, in order, to find season and episode (and the series name when the file name carries it).</summary>
    public static IReadOnlyList<EpisodeExpression> Expressions { get; } =
        [
            // *** Begin Kodi Standard Naming
            // <!-- foo.s01.e01, foo.s01_e01, S01E02 foo, S01 - E02 -->
            new EpisodeExpression(@".*(\\|\/)(?<seriesname>((?![Ss]([0-9]+)[][ ._-]*[Ee]([0-9]+))[^\\\/])*)?[Ss](?<seasonnumber>[0-9]+)[][ ._-]*[Ee](?<epnumber>[0-9]+)([^\\/]*)$")
            {
                IsNamed = true
            },
            // <!-- foo.ep01, foo.EP_01 -->
            new EpisodeExpression(@"[\._ -]()[Ee][Pp]_?([0-9]+)([^\\/]*)$"),
            // <!-- foo.E01., foo.e01. -->
            new EpisodeExpression(@"[^\\/]*?()\.?[Ee]([0-9]+)\.([^\\/]*)$"),
            new EpisodeExpression("(?<year>[0-9]{4})[._ -](?<month>[0-9]{2})[._ -](?<day>[0-9]{2})", true)
            {
                DateTimeFormats =
                [
                    "yyyy.MM.dd",
                    "yyyy-MM-dd",
                    "yyyy_MM_dd",
                    "yyyy MM dd"
                ]
            },
            new EpisodeExpression("(?<day>[0-9]{2})[._ -](?<month>[0-9]{2})[._ -](?<year>[0-9]{4})", true)
            {
                DateTimeFormats =
                [
                    "dd.MM.yyyy",
                    "dd-MM-yyyy",
                    "dd_MM_yyyy",
                    "dd MM yyyy"
                ]
            },

            // This isn't a Kodi naming rule, but the expression below causes false episode numbers for
            // Title Season X Episode X naming schemes.
            // "Series Season X Episode X - Title.avi", "Series S03 E09.avi", "s3 e9 - Title.avi"
            new EpisodeExpression(@".*[\\\/]((?<seriesname>[^\\/]+?)\s)?[Ss](?:eason)?\s*(?<seasonnumber>[0-9]+)\s+[Ee](?:pisode)?\s*(?<epnumber>[0-9]+).*$")
            {
                IsNamed = true
            },

            // Not a Kodi rule as well, but the expression below also causes false positives,
            // so we make sure this one gets tested first.
            // "Foo Bar 889"
            // Names carrying an SxxEyy marker are excluded because the Kodi expression above already covers them.
            // Without that guard this expression reads digits out of the title instead, turning
            // "S01E01 1-23-45 [Bluray-1080p]" into episodes 1 through 45.
            new EpisodeExpression(@".*[\\\/](?![Ee]pisode)(?![^\\\/]*[Ss][0-9]+[][ ._-]*[Ee][0-9]+)(?<seriesname>[\w\s]+?)\s(?<epnumber>[0-9]{1,4})(-(?<endingepnumber>[0-9]{2,4}))*[^\\\/x]*$")
            {
                IsNamed = true
            },

            new EpisodeExpression(@"[\\\/\._ \[\(-]([0-9]+)x([0-9]+(?:(?:[a-i]|\.[1-9])(?![0-9]))?)([^\\\/]*)$")
            {
                SupportsAbsoluteEpisodeNumbers = true
            },

            // Not a Kodi rule as well, but below rule also causes false positives for triple-digit episode names
            // [bar] Foo - 1 [baz] special case of below expression to prevent false positives with digits in the series name
            // Stratos: the name and number are read from the file name only (the last segment). The bracket group is
            // either in the file name before them or in a folder above ("[Group] Show/Show-05.mkv", one look-behind);
            // the file name must hold a bracket group (one look-ahead), the name follows a ']' with no bracket in
            // between, and it starts where a run of name characters starts. The original nested lazy loops over the
            // whole path were exponential on "[a][a][a]..." (SEC-03.0); a first rewrite with three adjacent loops was
            // still cubic on one long name (second read SEC-02.R1: 1 s at 1,000 characters).
            // Stratos (GAPS #38): the name may hold the punctuation of real titles ("Toradora!", "Steins;Gate", "Kaiju No. 8",
            // "Journey's End"), the number a version ("01v2") and a last episode ("01-02"); same character class in the
            // look-behind and the name, so the name still starts where a run of name characters starts.
            new EpisodeExpression(@"(?<![^\\\/\n])(?=[^\\\/]*$)(?:(?=[^\\\/\n]*\[[^\]\\\/\n]*\])[^\\\/\n]*\][^\[\]\\\/\n]*?|(?<=\[[^\]\n]*\][^\n]*[\\\/])[^\\\/\n]*?)(?<![-\w\s'’!;.,&:+])(?<seriesname>[-\w\s'’!;.,&:+]+?)[\s_]*-[\s_]*(?<epnumber>[0-9]+)(?:v[0-9]+)?(?:-(?<endingepnumber>[0-9]+))?[^\\\/\n]*$")
            {
                IsNamed = true
            },

            // "Name - 101.mkv", "Name - 101 [720p].mkv", "Name - 101 (2020).mkv"
            // Handles absolute episode numbers with hyphen delimiter (common in anime)
            // Without brackets (bracketed version handled above)
            // Stratos: the brackets after the number stay within the file name and are read once (atomic, each group
            // up to its last closing bracket, so "(A (B))" still counts), not split in every possible way, which was
            // exponential on "Name - 1[a][a][a]..." (SEC-03.0).
            new EpisodeExpression(@".*[\\\/](?<seriesname>[^\\\/]+?)[\s_]+-[\s_]+(?<epnumber>[0-9]+)(?:v[0-9]+)?[\s_]*(?>(?:\[[^\\\/\n]*\]|\([^\\\/\n]*\))*)[\s_]*(?:\.\w+)?$")
            {
                IsNamed = true
            },

            // Stratos (GAPS #38): "Show - 105 - The Return.mkv": three or four digits between hyphens are an absolute episode
            // number, not season 1 episode 05 (the "SSEE" expression below would read them so). A year is not one.
            new EpisodeExpression(@".*[\\\/](?![Ee]pisode)(?![^\\\/]*[Ss][0-9]+[][ ._-]*[Ee][0-9]+)(?<seriesname>[^\\\/]+?)[\s_]+-[\s_]+(?!(?:19|20)[0-9]{2}[\s_])(?<epnumber>[0-9]{3,4})[\s_]+-[\s_]+[^\\\/]+$")
            {
                IsNamed = true
            },

            // Stratos (GAPS #50): "Naruto.026-027.mkv", "Show_105-106.mkv": a name, a separator, and two numbers: the
            // first and last episode of a double episode. Without it the "SSEE" expression below reads the digits as
            // season 0, episode 27. The numbers stay absolute (no season); a season folder or a library of series
            // gives the season. Read before the "SSEE" expression for that reason.
            new EpisodeExpression(@".*[\\\/](?![Ee]pisode)(?![^\\\/]*[Ss][0-9]+[][ ._-]*[Ee][0-9]+)(?<seriesname>[^\\\/]+?)[\s._](?<epnumber>[0-9]{2,4})-(?<endingepnumber>[0-9]{2,4})(?![0-9pPiI])[^\\\/]*$")
            {
                IsNamed = true
            },

            // /server/anything_102.mp4
            // /server/james.corden.2017.04.20.anne.hathaway.720p.hdtv.x264-crooks.mkv
            // /server/anything_1996.11.14.mp4
            // The series-name guard checks only whether the next three characters are digits; bounding it avoids
            // rescanning a long digit run at every possible start.
            new EpisodeExpression(@"[\\/._ -](?<seriesname>(?![0-9]{3})([^\\\/_])*)[\\\/._ -](?<seasonnumber>[0-9]+)(?<epnumber>[0-9][0-9](?:(?:[a-i]|\.[1-9])(?![0-9]))?)([._ -][^\\\/]*)$")
            {
                IsOptimistic = true,
                IsNamed = true,
                SupportsAbsoluteEpisodeNumbers = false,
                ReadsSeasonFromDigits = true
            },
            new EpisodeExpression(@"[\/._ -]p(?:ar)?t[_. -]()([ivx]+|[0-9]+)([._ -][^\/]*)$")
            {
                SupportsAbsoluteEpisodeNumbers = true
            },

            // *** End Kodi Standard Naming

            // "Episode 16", "Episode 16 - Title"
            new EpisodeExpression(@"[Ee]pisode (?<epnumber>[0-9]+)(-(?<endingepnumber>[0-9]+))?[^\\\/]*$")
            {
                IsNamed = true
            },

            new EpisodeExpression(@".*(\\|\/)[sS]?(?<seasonnumber>[0-9]+)[xX](?<epnumber>[0-9]+)[^\\\/]*$")
            {
                IsNamed = true
            },

            new EpisodeExpression(@".*(\\|\/)[sS](?<seasonnumber>[0-9]+)[x,X]?[eE](?<epnumber>[0-9]+)[^\\\/]*$")
            {
                IsNamed = true
            },

            new EpisodeExpression(@".*(\\|\/)(?<seriesname>((?![sS]?[0-9]{1,4}[xX][0-9]{1,3})[^\\\/])*)?([sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]+))[^\\\/]*$")
            {
                IsNamed = true
            },

            new EpisodeExpression(@".*(\\|\/)(?<seriesname>[^\\\/]*)[sS](?<seasonnumber>[0-9]{1,4})[xX\.]?[eE](?<epnumber>[0-9]+)[^\\\/]*$")
            {
                IsNamed = true
            },

            // "01.avi"
            new EpisodeExpression(@".*[\\\/](?<epnumber>[0-9]+)(-(?<endingepnumber>[0-9]+))*\.\w+$")
            {
                IsOptimistic = true,
                IsNamed = true
            },

            // "1-12 episode title"
            new EpisodeExpression("([0-9]+)-([0-9]+)"),

            // "01 - blah.avi", "01-blah.avi"
            new EpisodeExpression(@".*(\\|\/)(?<epnumber>[0-9]{1,3})(-(?<endingepnumber>[0-9]{2,3}))*\s?-\s?[^\\\/]*$")
            {
                IsOptimistic = true,
                IsNamed = true
            },

            // "01.blah.avi"
            new EpisodeExpression(@".*(\\|\/)(?<epnumber>[0-9]{1,3})(-(?<endingepnumber>[0-9]{2,3}))*\.[^\\\/]+$")
            {
                IsOptimistic = true,
                IsNamed = true
            },

            // "blah - 01.avi", "blah 2 - 01.avi", "blah - 01 blah.avi", "blah 2 - 01 blah", "blah - 01 - blah.avi", "blah 2 - 01 - blah"
            new EpisodeExpression(@".*[\\\/][^\\\/]* - (?<epnumber>[0-9]{1,3})(-(?<endingepnumber>[0-9]{2,3}))*[^\\\/]*$")
            {
                IsOptimistic = true,
                IsNamed = true
            },

            // "01 episode title.avi"
            new EpisodeExpression(@"[Ss]eason[\._ ](?<seasonnumber>[0-9]+)[\\\/](?<epnumber>[0-9]{1,3})([^\\\/]*)$")
            {
                IsOptimistic = true,
                IsNamed = true
            },

            // Series and season only expression
            // "the show/season 1", "the show/s01"
            // Stratos: "(.*/)*" became "(.*/)?" (the same positions without exponential backtracking over many folders),
            // anchored to the line start, behind a look-ahead that gives up early without a season marker (SEC-03.0).
            new EpisodeExpression(@"(?m:^)(?=.*\/[Ss](?:eason)?[\. _\-]*[0-9])(.*(\\|\/))?(?<seriesname>.+)\/[Ss](eason)?[\. _\-]*(?<seasonnumber>[0-9]+)")
            {
                IsNamed = true
            },

            // Series and season only expression
            // "the show S01", "the show season 1"
            // Stratos: rewritten like the one above (SEC-03.0).
            new EpisodeExpression(@"(?m:^)(?=.*[\. _\-][sS](?:eason)?[\. _\-]*[0-9])(.*(\\|\/))?(?<seriesname>.+)[\. _\-]+[sS](eason)?[\. _\-]*(?<seasonnumber>[0-9]+)")
            {
                IsNamed = true
            },

            // Anime style expression
            // "[Group][Series Name][21][1080p][FLAC][HASH]"
            // "[Group] Series Name [04][BDRIP]"
            // Stratos: the bare series name stays within one path segment and is atomic, so a long path without
            // brackets is no longer scanned to its end from every position (SEC-03.0).
            new EpisodeExpression(@"(?:\[(?:[^\]]+)\]\s*)?(?<seriesname>\[[^\]]+\]|(?>[^[\]\\\/]+))\s*\[(?<epnumber>[0-9]{1,4})\]")
            {
                IsNamed = true
            },
        ];

    /// <summary>
    /// Gets the expressions that find the last episode of a multi-episode file (<c>S01E01-E04</c>,
    /// <c>02x03-04-15</c>). They run after a first expression has found the first episode.
    /// </summary>
    public static IReadOnlyList<EpisodeExpression> MultipleEpisodeExpressions { get; } =
        new[]
        {
            @".*(\\|\/)[sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3})((-| - )[0-9]{1,4}[eExX](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)[sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3})((-| - )[0-9]{1,4}[xX][eE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)[sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3})((-| - )?[xXeE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)[sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3})(-[xE]?[eE]?(?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>((?![sS]?[0-9]{1,4}[xX][0-9]{1,3})[^\\\/])*)?([sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3}))((-| - )[0-9]{1,4}[xXeE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>((?![sS]?[0-9]{1,4}[xX][0-9]{1,3})[^\\\/])*)?([sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3}))((-| - )[0-9]{1,4}[xX][eE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>((?![sS]?[0-9]{1,4}[xX][0-9]{1,3})[^\\\/])*)?([sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3}))((-| - )?[xXeE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>((?![sS]?[0-9]{1,4}[xX][0-9]{1,3})[^\\\/])*)?([sS]?(?<seasonnumber>[0-9]{1,4})[xX](?<epnumber>[0-9]{1,3}))(-[xX]?[eE]?(?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>[^\\\/]*)[sS](?<seasonnumber>[0-9]{1,4})[xX\.]?[eE](?<epnumber>[0-9]{1,3})((-| - )?[xXeE](?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$",
            @".*(\\|\/)(?<seriesname>[^\\\/]*)[sS](?<seasonnumber>[0-9]{1,4})[xX\.]?[eE](?<epnumber>[0-9]{1,3})(-[xX]?[eE]?(?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$"
        }.Select(i => new EpisodeExpression(i)
        {
            IsNamed = true
        }).ToArray();
}
