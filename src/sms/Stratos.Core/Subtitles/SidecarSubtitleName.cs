// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>
/// Reads the name of a subtitle file that lies next to a video: <c>Movie.srt</c>, <c>Movie.hr.srt</c>,
/// <c>Movie.en.forced.srt</c>, <c>Movie.eng.sdh.srt</c>, <c>Movie.Croatian.srt</c> (SUB-01.1).
/// </summary>
/// <remarks>
/// The name must start with the video's name, followed by nothing or a separator; the words after it, between dots,
/// underscores, or spaces, are the language, the flags (<c>forced</c>, <c>sdh</c>/<c>cc</c>/<c>hearingimpaired</c>,
/// <c>default</c>) and, for any other word, the title. The first word that is a language counts. <c>hi</c> is Hindi, not
/// "hearing impaired".
/// </remarks>
public static class SidecarSubtitleName
{
    /// <summary>The extensions that count as subtitle files, with the codec each one holds.</summary>
    private static readonly Dictionary<string, string> _codecs = new(StringComparer.OrdinalIgnoreCase)
    {
        [".srt"] = "subrip",
        [".ass"] = "ass",
        [".ssa"] = "ssa",
        [".vtt"] = "webvtt",
        [".sub"] = "microdvd",
        [".idx"] = "dvd_subtitle",
        [".sup"] = "hdmv_pgs_subtitle",
    };

    private static readonly char[] _separators = ['.', '_', ' '];

    /// <summary>Gets whether a file name has the extension of a subtitle file.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns><c>true</c> for <c>.srt .ass .ssa .vtt .sub .idx .sup</c>.</returns>
    public static bool IsSubtitleFile(string fileName) => _codecs.ContainsKey(Path.GetExtension(fileName));

    /// <summary>Tries to read a file name as the subtitle of a video.</summary>
    /// <param name="fileName">The file name with its extension, without a folder.</param>
    /// <param name="videoName">The name of the video file without its extension.</param>
    /// <param name="subtitle">The result, when the file belongs to the video.</param>
    /// <returns><c>true</c> when it is a subtitle file whose name starts with <paramref name="videoName"/>.</returns>
    public static bool TryParse(string fileName, string videoName, out SidecarSubtitle subtitle)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(videoName);
        subtitle = null!;
        if (!_codecs.TryGetValue(Path.GetExtension(fileName), out var codec) || videoName.Length == 0)
        {
            return false;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        if (!name.StartsWith(videoName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = name[videoName.Length..];
        if (rest.Length > 0 && !_separators.Contains(rest[0]))
        {
            return false;
        }

        subtitle = ReadWords(codec, rest);
        return true;
    }

    /// <summary>
    /// Tries to read a file name that does not start with the video's name (<c>en.srt</c>, <c>fr.forced.srt</c>) as the
    /// subtitle of the only video in its folder (OREQ-05).
    /// </summary>
    /// <param name="fileName">The file name with its extension, without a folder.</param>
    /// <param name="subtitle">The result, when the name starts with a language word.</param>
    /// <returns>
    /// <c>true</c> when it is a subtitle file whose first word is a language. The caller must have checked that the
    /// folder holds exactly one video: with two, the file is not guessed at.
    /// </returns>
    public static bool TryParseLoneFile(string fileName, out SidecarSubtitle subtitle)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        subtitle = null!;
        if (!_codecs.TryGetValue(Path.GetExtension(fileName), out var codec))
        {
            return false;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        var first = name.Split(_separators, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null || LanguageCodes.Normalize(first) is null)
        {
            return false;
        }

        subtitle = ReadWords(codec, name);
        return true;
    }

    private static SidecarSubtitle ReadWords(string codec, string rest)
    {
        string? language = null;
        string? title = null;
        bool forced = false, hearingImpaired = false, isDefault = false;
        foreach (var word in rest.Split(_separators, StringSplitOptions.RemoveEmptyEntries))
        {
            switch (word.ToLowerInvariant())
            {
                case "forced":
                    forced = true;
                    continue;
                case "sdh" or "cc" or "hearingimpaired":
                    hearingImpaired = true;
                    continue;
                case "default":
                    isDefault = true;
                    continue;
            }

            if (language is null && LanguageCodes.Normalize(word) is { } code)
            {
                language = code;
            }
            else
            {
                title = title is null ? word : title + " " + word;
            }
        }

        return new SidecarSubtitle(codec, language, title, forced, hearingImpaired, isDefault);
    }
}
