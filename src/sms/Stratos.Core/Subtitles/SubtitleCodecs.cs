// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>Tells what kind of subtitle a codec name (as FFmpeg writes it) is (SUB-02).</summary>
public static class SubtitleCodecs
{
    private static readonly HashSet<string> _image = new(StringComparer.OrdinalIgnoreCase)
    {
        "dvd_subtitle", "hdmv_pgs_subtitle", "dvb_subtitle", "xsub", "dvb_teletext",
    };

    /// <summary>Gets whether the subtitles are pictures (VobSub, PGS, DVB). They cannot be turned into text; a client that cannot draw them needs them burned into the video.</summary>
    /// <param name="codec">The codec name.</param>
    /// <returns><c>true</c> for a bitmap subtitle codec.</returns>
    public static bool IsImage(string? codec) => codec is not null && _image.Contains(codec);

    /// <summary>Gets whether the codec is Advanced SubStation Alpha, which players such as mpv render with its styles.</summary>
    /// <param name="codec">The codec name.</param>
    /// <returns><c>true</c> for <c>ass</c> and <c>ssa</c>.</returns>
    public static bool IsAss(string? codec) => string.Equals(codec, "ass", StringComparison.OrdinalIgnoreCase) || string.Equals(codec, "ssa", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets whether the codec is plain SubRip.</summary>
    /// <param name="codec">The codec name.</param>
    /// <returns><c>true</c> for <c>subrip</c> (and its FFmpeg alias <c>srt</c>).</returns>
    public static bool IsSubRip(string? codec) => string.Equals(codec, "subrip", StringComparison.OrdinalIgnoreCase) || string.Equals(codec, "srt", StringComparison.OrdinalIgnoreCase);
}
