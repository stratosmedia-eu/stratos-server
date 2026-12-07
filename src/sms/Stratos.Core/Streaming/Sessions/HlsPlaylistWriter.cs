// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Stratos.Core.Streaming.Sessions;

/// <summary>
/// Writes the HLS playlists of a session (RFC 8216) with URIs the caller chooses, so the native routes and the
/// Jellyfin-compatible routes serve the same session with their own URL forms (STR-03, JFC-04b).
/// </summary>
public static class HlsPlaylistWriter
{
    /// <summary>The <c>BANDWIDTH</c> of a variant whose rate is not known: high, so no player picks a lower variant that does not exist.</summary>
    public const long UnknownBandwidth = 40_000_000;

    private const string SubtitleGroup = "subs";

    /// <summary>Writes a master playlist with one variant.</summary>
    /// <param name="bandwidth">The variant's peak rate in bits per second, or <c>null</c> when unknown.</param>
    /// <param name="audioOnly">Whether the variant has no video (then <c>CODECS</c> names AAC, so players do not wait for video).</param>
    /// <param name="mediaUri">The URI of the media playlist, relative to the master playlist or absolute.</param>
    /// <param name="subtitles">The WebVTT subtitle tracks to offer as renditions, or <c>null</c> for none.</param>
    /// <returns>The playlist.</returns>
    public static string Master(long? bandwidth, bool audioOnly, string mediaUri, IReadOnlyList<HlsSubtitleRendition>? subtitles = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(mediaUri);

        var text = new StringBuilder().Append("#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-INDEPENDENT-SEGMENTS\n");
        foreach (var track in subtitles ?? [])
        {
            text.Append("#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"").Append(SubtitleGroup).Append("\",NAME=\"").Append(Quote(track.Name)).Append('"');
            if (track.Language is { Length: > 0 } language)
            {
                text.Append(",LANGUAGE=\"").Append(language).Append('"');
            }

            text.Append(track.IsDefault ? ",DEFAULT=YES" : ",DEFAULT=NO")
                .Append(",AUTOSELECT=YES")
                .Append(track.IsForced ? ",FORCED=YES" : ",FORCED=NO")
                .Append(",URI=\"").Append(Quote(track.Uri)).Append("\"\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"#EXT-X-STREAM-INF:BANDWIDTH={bandwidth ?? UnknownBandwidth}");
        if (audioOnly)
        {
            text.Append(",CODECS=\"mp4a.40.2\"");
        }

        if (subtitles is { Count: > 0 })
        {
            text.Append(",SUBTITLES=\"").Append(SubtitleGroup).Append('"');
        }

        return text.Append('\n').Append(mediaUri).Append('\n').ToString();
    }

    /// <summary>Writes the media playlist of a subtitle track: one WebVTT file that covers the whole running time.</summary>
    /// <param name="durationSeconds">The running time of the item, in seconds (rounded up; at least one).</param>
    /// <param name="fileUri">The URI of the WebVTT file, relative to the playlist or absolute.</param>
    /// <returns>The playlist.</returns>
    public static string SubtitleMedia(double durationSeconds, string fileUri)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileUri);

        var seconds = Math.Max(1, (int)Math.Ceiling(durationSeconds));
        return new StringBuilder()
            .Append("#EXTM3U\n#EXT-X-VERSION:7\n")
            .Append(CultureInfo.InvariantCulture, $"#EXT-X-TARGETDURATION:{seconds}\n")
            .Append("#EXT-X-MEDIA-SEQUENCE:0\n#EXT-X-PLAYLIST-TYPE:VOD\n")
            .Append(CultureInfo.InvariantCulture, $"#EXTINF:{seconds}.000,\n")
            .Append(fileUri).Append("\n#EXT-X-ENDLIST\n")
            .ToString();
    }

    // Attribute values are quoted strings that cannot hold a quote or a line break.
    private static string Quote(string value) => value.Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ');

    /// <summary>Writes a media playlist.</summary>
    /// <param name="segments">The segments to list.</param>
    /// <param name="initUri">The URI of the fMP4 initialization segment.</param>
    /// <param name="segmentUri">Makes the URI of a segment from its number.</param>
    /// <returns>The playlist: <c>VOD</c> when every segment is listed, <c>EVENT</c> while it grows.</returns>
    public static string Media(PlaybackSegmentList segments, string initUri, Func<int, string> segmentUri)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentException.ThrowIfNullOrEmpty(initUri);
        ArgumentNullException.ThrowIfNull(segmentUri);

        var text = new StringBuilder()
            .Append("#EXTM3U\n#EXT-X-VERSION:7\n")
            .Append(CultureInfo.InvariantCulture, $"#EXT-X-TARGETDURATION:{segments.TargetSeconds}\n")
            .Append("#EXT-X-MEDIA-SEQUENCE:0\n")
            .Append("#EXT-X-PLAYLIST-TYPE:").Append(segments.IsVod ? "VOD" : "EVENT").Append('\n')
            .Append("#EXT-X-INDEPENDENT-SEGMENTS\n")
            .Append("#EXT-X-MAP:URI=\"").Append(initUri).Append("\"\n");
        foreach (var (index, seconds) in segments.Segments)
        {
            text.Append(CultureInfo.InvariantCulture, $"#EXTINF:{seconds:0.000},\n").Append(segmentUri(index)).Append('\n');
        }

        return (segments.IsComplete ? text.Append("#EXT-X-ENDLIST\n") : text).ToString();
    }
}
