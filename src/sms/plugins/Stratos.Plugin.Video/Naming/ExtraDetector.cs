// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: path-only (no file system, no library root), video rules only, the immediate folder or the folder itself is checked, 2026-10-11; folder names bonus, bonuses, bonus features, bonus material and special features added (GAPS #51), 2026-10-16; filename rules compare the name without trailing digits as in Jellyfin 12.2, 2026-10-22.
// Derived from: jellyfin/Emby.Naming/Video/ExtraRuleResolver.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Video/ExtraRule.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Common/NamingOptions.cs @ 83d0d0e

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Recognises extras folders (<c>trailers</c>, <c>featurettes</c>, <c>extras</c>, …) and extras and sample
/// files (<c>300-trailer.mkv</c>, <c>sample.mp4</c>), so the scanner can leave them out of the library items.
/// </summary>
internal static class ExtraDetector
{
    private enum ExtraRuleType
    {
        /// <summary>The file name without extension equals the token.</summary>
        Filename,

        /// <summary>The file name without extension (and without trailing digits) ends with the token.</summary>
        Suffix,

        /// <summary>The name of the containing folder equals the token.</summary>
        DirectoryName,
    }

    private static readonly ExtraRule[] _rules =
    [
        new(VideoExtraKind.Trailer, ExtraRuleType.DirectoryName, "trailers"),
        new(VideoExtraKind.ThemeVideo, ExtraRuleType.DirectoryName, "backdrops"),
        new(VideoExtraKind.BehindTheScenes, ExtraRuleType.DirectoryName, "behind the scenes"),
        new(VideoExtraKind.DeletedScene, ExtraRuleType.DirectoryName, "deleted scenes"),
        new(VideoExtraKind.Interview, ExtraRuleType.DirectoryName, "interviews"),
        new(VideoExtraKind.Scene, ExtraRuleType.DirectoryName, "scenes"),
        new(VideoExtraKind.Sample, ExtraRuleType.DirectoryName, "samples"),
        new(VideoExtraKind.Sample, ExtraRuleType.DirectoryName, "sample"),
        new(VideoExtraKind.ShortFilm, ExtraRuleType.DirectoryName, "shorts"),
        new(VideoExtraKind.Featurette, ExtraRuleType.DirectoryName, "featurettes"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "extras"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "extra"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "other"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "bonus"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "bonuses"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "bonus features"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "bonus material"),
        new(VideoExtraKind.Other, ExtraRuleType.DirectoryName, "special features"),
        new(VideoExtraKind.Clip, ExtraRuleType.DirectoryName, "clips"),
        new(VideoExtraKind.Trailer, ExtraRuleType.Filename, "trailer"),
        new(VideoExtraKind.Sample, ExtraRuleType.Filename, "sample"),
        new(VideoExtraKind.Trailer, ExtraRuleType.Suffix, "-trailer"),
        new(VideoExtraKind.Trailer, ExtraRuleType.Suffix, ".trailer"),
        new(VideoExtraKind.Trailer, ExtraRuleType.Suffix, "_trailer"),
        new(VideoExtraKind.Trailer, ExtraRuleType.Suffix, "- trailer"),
        new(VideoExtraKind.Sample, ExtraRuleType.Suffix, "-sample"),
        new(VideoExtraKind.Sample, ExtraRuleType.Suffix, ".sample"),
        new(VideoExtraKind.Sample, ExtraRuleType.Suffix, "_sample"),
        new(VideoExtraKind.Sample, ExtraRuleType.Suffix, "- sample"),
        new(VideoExtraKind.Scene, ExtraRuleType.Suffix, "-scene"),
        new(VideoExtraKind.Clip, ExtraRuleType.Suffix, "-clip"),
        new(VideoExtraKind.Interview, ExtraRuleType.Suffix, "-interview"),
        new(VideoExtraKind.BehindTheScenes, ExtraRuleType.Suffix, "-behindthescenes"),
        new(VideoExtraKind.DeletedScene, ExtraRuleType.Suffix, "-deleted"),
        new(VideoExtraKind.DeletedScene, ExtraRuleType.Suffix, "-deletedscene"),
        new(VideoExtraKind.Featurette, ExtraRuleType.Suffix, "-featurette"),
        new(VideoExtraKind.ShortFilm, ExtraRuleType.Suffix, "-short"),
        new(VideoExtraKind.Other, ExtraRuleType.Suffix, "-extra"),
        new(VideoExtraKind.Other, ExtraRuleType.Suffix, "-other"),
    ];

    /// <summary>Tells whether a path is an extra, and which kind.</summary>
    /// <param name="relativePath">The path relative to the library root, with <c>/</c> separators.</param>
    /// <param name="isDirectory">Whether the path is a folder. A folder is an extra when its own name is an extras folder name, so the scanner can skip it whole.</param>
    /// <param name="extrasFolderIsSpecials">When <c>true</c>, a folder named <c>extras</c> is not an extra: in a TV library it holds the specials (season 0).</param>
    /// <returns>The kind of extra, or <c>null</c> when the path is a regular item.</returns>
    public static VideoExtraKind? Detect(string relativePath, bool isDirectory, bool extrasFolderIsSpecials = false)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        // The folder that decides: the entry itself when it is a folder, else the one that contains the file.
        var directoryName = isDirectory ? segments[^1] : segments.Length > 1 ? segments[^2] : null;
        var fileName = isDirectory ? null : Path.GetFileNameWithoutExtension(segments[^1]);
        var isVideoFile = !isDirectory && VideoFileTypes.IsVideoFile(segments[^1]);

        // Trailing digits are dropped for suffix rules so "-trailer2" is still a trailer, and "trailer2" or "sample1" match the filename rules (Jellyfin 12.2).
        var trimmedFileName = fileName?.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        foreach (var rule in _rules)
        {
            var isMatch = rule.RuleType switch
            {
                ExtraRuleType.DirectoryName => directoryName is not null
                    && directoryName.Equals(rule.Token, StringComparison.OrdinalIgnoreCase)
                    && !(extrasFolderIsSpecials && rule.Token.Equals("extras", StringComparison.OrdinalIgnoreCase))
                    && (isDirectory || isVideoFile),
                ExtraRuleType.Filename => isVideoFile && trimmedFileName is not null && trimmedFileName.Equals(rule.Token, StringComparison.OrdinalIgnoreCase),
                ExtraRuleType.Suffix => isVideoFile && trimmedFileName is not null && trimmedFileName.EndsWith(rule.Token, StringComparison.OrdinalIgnoreCase),
                _ => false,
            };

            if (isMatch)
            {
                return rule.Kind;
            }
        }

        return null;
    }

    private sealed record ExtraRule(VideoExtraKind Kind, ExtraRuleType RuleType, string Token);
}
