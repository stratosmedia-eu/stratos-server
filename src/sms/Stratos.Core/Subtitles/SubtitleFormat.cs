// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>A text format the server delivers subtitles in (SUB-02).</summary>
public enum SubtitleFormat
{
    /// <summary>WebVTT (<c>text/vtt</c>): browsers, Tizen, webOS, Media3.</summary>
    WebVtt,

    /// <summary>SubRip (<c>application/x-subrip</c>).</summary>
    SubRip,

    /// <summary>Advanced SubStation Alpha with its styles, for players that render it (mpv).</summary>
    Ass,
}

/// <summary>File extension and media type of a <see cref="SubtitleFormat"/>, and the reverse.</summary>
public static class SubtitleFormats
{
    /// <summary>Gets the file extension without the dot.</summary>
    /// <param name="format">The format.</param>
    /// <returns><c>vtt</c>, <c>srt</c>, or <c>ass</c>.</returns>
    public static string Extension(SubtitleFormat format) => format switch
    {
        SubtitleFormat.WebVtt => "vtt",
        SubtitleFormat.SubRip => "srt",
        SubtitleFormat.Ass => "ass",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown subtitle format."),
    };

    /// <summary>Gets the media type of the delivered file, with the UTF-8 charset.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The <c>Content-Type</c> value.</returns>
    public static string ContentType(SubtitleFormat format) => format switch
    {
        SubtitleFormat.WebVtt => "text/vtt; charset=utf-8",
        SubtitleFormat.SubRip => "application/x-subrip; charset=utf-8",
        SubtitleFormat.Ass => "text/x-ssa; charset=utf-8",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown subtitle format."),
    };

    /// <summary>Reads a format from a file extension or a Jellyfin format name.</summary>
    /// <param name="name">The extension or name (<c>vtt</c>, <c>webvtt</c>, <c>srt</c>, <c>subrip</c>, <c>ass</c>, <c>ssa</c>), any case, with or without a dot.</param>
    /// <param name="format">The format, when the name is known.</param>
    /// <returns><c>true</c> when the name is one of the three formats (<c>ssa</c> counts as <see cref="SubtitleFormat.Ass"/>).</returns>
    public static bool TryParse(string? name, out SubtitleFormat format)
    {
        switch (name?.TrimStart('.').ToLowerInvariant())
        {
            case "vtt" or "webvtt":
                format = SubtitleFormat.WebVtt;
                return true;
            case "srt" or "subrip":
                format = SubtitleFormat.SubRip;
                return true;
            case "ass" or "ssa":
                format = SubtitleFormat.Ass;
                return true;
            default:
                format = default;
                return false;
        }
    }
}
