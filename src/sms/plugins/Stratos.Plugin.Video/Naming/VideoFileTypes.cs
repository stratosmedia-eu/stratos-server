// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: extension list as a frozen set, no stub files, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Common/NamingOptions.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Video/VideoResolver.cs @ 83d0d0e

using System.Collections.Frozen;

namespace Stratos.Plugin.Video.Naming;

/// <summary>Which file names the Video plugin treats as video files.</summary>
internal static class VideoFileTypes
{
    private static readonly FrozenSet<string> _extensions = new[]
    {
        ".001",
        ".3g2",
        ".3gp",
        ".amv",
        ".asf",
        ".asx",
        ".avi",
        ".bin",
        ".bivx",
        ".divx",
        ".dv",
        ".dvr-ms",
        ".f4v",
        ".fli",
        ".flv",
        ".ifo",
        ".img",
        ".iso",
        ".m2t",
        ".m2ts",
        ".m2v",
        ".m4v",
        ".mkv",
        ".mk3d",
        ".mov",
        ".mp4",
        ".mpe",
        ".mpeg",
        ".mpg",
        ".mts",
        ".mxf",
        ".nrg",
        ".nsv",
        ".nuv",
        ".ogm",
        ".ogv",
        ".pva",
        ".qt",
        ".rec",
        ".rm",
        ".rmvb",
        ".strm",
        ".svq3",
        ".tp",
        ".ts",
        ".ty",
        ".viv",
        ".vob",
        ".vp3",
        ".webm",
        ".wmv",
        ".wtv",
        ".xvid"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells whether a path ends in a video file extension.</summary>
    /// <param name="path">A file name or path.</param>
    /// <returns><c>true</c> for a known video extension (<c>.mkv</c>, <c>.mp4</c>, <c>.iso</c>, …).</returns>
    public static bool IsVideoFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _extensions.Contains(Path.GetExtension(path));
    }
}
