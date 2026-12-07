// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaEngine.Hls;
using Stratos.MediaServer.Endpoints;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Streaming.Hls;

/// <summary>
/// The native API's playlists of a session (STR-03.2), written by <see cref="HlsPlaylistWriter"/>: every URI carries the
/// session and the stream token, because players do not pass a query on.
/// </summary>
internal static partial class HlsPlaylists
{
    /// <summary>The name of the one variant (the <c>{quality}</c> part of the segment URLs).</summary>
    public const string Variant = "main";

    /// <summary>The path part below the stream URL that holds the subtitle playlists.</summary>
    public const string SubtitleDirectory = "subtitles";

    /// <summary>Writes the master playlist.</summary>
    /// <param name="session">The session.</param>
    /// <param name="token">The stream token of the request.</param>
    /// <param name="tracks">The item's track list; its text subtitles become WebVTT renditions (SUB-03.2).</param>
    /// <returns>The playlist.</returns>
    public static string Master(HlsSession session, string token, IReadOnlyList<MediaStreamDto> tracks)
    {
        var query = Query(session, token);
        var renditions = tracks
            .Where(track => track.Kind == MediaStreamKind.Subtitle
                && !track.NeedsBurnIn
                && !(session.Decision.BurnInSubtitles && session.Decision.SubtitleStreamIndex == track.Index))
            .Select(track => new HlsSubtitleRendition(
                Name(track),
                LanguageTag().IsMatch(track.LanguageTag ?? string.Empty) ? track.LanguageTag : null,
                track.IsDefault,
                track.IsForced,
                $"{SubtitleDirectory}/{track.Index.ToString(CultureInfo.InvariantCulture)}/main.m3u8{query}"))
            .ToArray();
        return HlsPlaylistWriter.Master(session.Decision.MaxBitrate, session.Decision.Video == StreamAction.None, $"{Variant}/main.m3u8{query}", renditions);
    }

    /// <summary>Writes the media playlist of one subtitle track: the WebVTT file of the subtitle endpoint, over the whole running time.</summary>
    /// <param name="token">The stream token of the request.</param>
    /// <param name="index">The track's index.</param>
    /// <param name="durationMs">The running time of the item, in milliseconds.</param>
    /// <returns>The playlist.</returns>
    public static string SubtitleMedia(string token, int index, long durationMs)
    {
        // From .../stream/subtitles/{index}/main.m3u8 three levels up is the item: .../items/{id}/.
        var file = $"../../../subtitles/{index.ToString(CultureInfo.InvariantCulture)}.vtt?{StreamEndpoints.TokenParameter}={Uri.EscapeDataString(token)}";
        return HlsPlaylistWriter.SubtitleMedia(durationMs / 1000.0, file);
    }

    /// <summary>Writes the media playlist.</summary>
    /// <param name="session">The session.</param>
    /// <param name="token">The stream token of the request.</param>
    /// <param name="cancellationToken">Token to cancel the read of the segment list.</param>
    /// <returns>The playlist.</returns>
    public static async Task<string> MediaAsync(HlsSession session, string token, CancellationToken cancellationToken = default)
    {
        var query = Query(session, token);
        return HlsPlaylistWriter.Media(await session.GetSegmentListAsync(cancellationToken).ConfigureAwait(false), HlsCommandFactory.InitName + query, index => HlsCommandFactory.SegmentName(index) + query);
    }

    private static string Name(MediaStreamDto track) =>
        !string.IsNullOrWhiteSpace(track.Title) ? track.Title
        : !string.IsNullOrWhiteSpace(track.LanguageTag) ? track.LanguageTag
        : string.Create(CultureInfo.InvariantCulture, $"Subtitles {track.Index}");

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex LanguageTag();

    private static string Query(HlsSession session, string token) =>
        string.Create(CultureInfo.InvariantCulture, $"?session={session.Id:N}&{StreamEndpoints.TokenParameter}={Uri.EscapeDataString(token)}");
}
