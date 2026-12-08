// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// The server's answer to a playback-info request: how to play the item and the URL to open.
/// </summary>
/// <remarks>
/// <see cref="ToString"/> leaves <see cref="StreamUrl"/> out, because the URL contains the stream
/// token and must not end up in logs.
/// </remarks>
public sealed record PlaybackInfoResponse
{
    /// <summary>The item the answer is for.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>How the server delivers the item.</summary>
    public required PlayMethod Method { get; init; }

    /// <summary>
    /// The <b>absolute</b> URL to hand to the player, including the stream token. Clients use it
    /// unchanged and never build stream URLs themselves; its host is not necessarily the server
    /// that answered.
    /// </summary>
    public required string StreamUrl { get; init; }

    /// <summary>
    /// When the stream token in <see cref="StreamUrl"/> expires. A client that resumes or seeks
    /// close to this time, or gets a 401 from the stream, asks for playback info again and reopens
    /// at the current position.
    /// </summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// The media type of what <see cref="StreamUrl"/> returns, for example <c>video/mp4</c> or
    /// <c>application/vnd.apple.mpegurl</c> for HLS.
    /// </summary>
    public required string ContentType { get; init; }

    /// <summary>
    /// Why direct play was not chosen, as codes from <see cref="PlaybackReasons"/>. Empty for
    /// <see cref="PlayMethod.DirectPlay"/>.
    /// </summary>
    public IReadOnlyList<string> Reasons { get; init => field = value ?? []; } = [];

    /// <summary>The streams of the source file, so the client can offer audio and subtitle choices.</summary>
    public IReadOnlyList<MediaStreamDto> Streams { get; init => field = value ?? []; } = [];

    /// <summary>The running time of the item, in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>The file chosen for a start position in a stacked film, when playback was requested by the film UUID.</summary>
    public Guid? PartId { get; init; }

    /// <summary>The requested start position within that file, in milliseconds.</summary>
    public long? PartPositionMs { get; init; }

    /// <summary>The audio stream the server selected, as the <see cref="MediaStreamDto.Index"/> of one of <see cref="Streams"/>.</summary>
    public int? AudioStreamIndex { get; init; }

    /// <summary>The subtitle stream the server selected. Omitted when subtitles are off.</summary>
    public int? SubtitleStreamIndex { get; init; }

    /// <summary>
    /// The remux or transcode session behind the stream. The client stops it with
    /// <c>DELETE /api/v1/sessions/{id}</c> when playback ends. Omitted for direct play.
    /// </summary>
    public Guid? SessionId { get; init; }

    /// <summary>
    /// How busy the server is, as a hint for choosing between servers. Always filled by the server (CONST-01);
    /// the type stays nullable for older answers.
    /// </summary>
    public ServerLoadDto? Load { get; init; }

    /// <summary>
    /// The ID of the server that answered (<c>serverId</c> of <c>GET /api/v1/system/info</c>), so a client that merges
    /// several servers (DECISIONS.md D-14) knows where this file lives.
    /// </summary>
    public Guid? ServerId { get; init; }

    /// <summary>The overall bitrate of the file, in bits per second, from its size and running time. Omitted when either is unknown.</summary>
    public long? Bitrate { get; init; }

    /// <summary>The width of the highest-resolution video stream, in pixels. Omitted without a video stream.</summary>
    public int? VideoWidth { get; init; }

    /// <summary>The height of the highest-resolution video stream, in pixels. Omitted without a video stream.</summary>
    public int? VideoHeight { get; init; }

    /// <summary>The HDR format of the video, omitted for SDR video and files without video.</summary>
    public HdrFormat? Hdr { get; init; }

    /// <summary>The selected transcode quality tier, omitted when video is not re-encoded.</summary>
    public string? Quality { get; init; }

    /// <summary>The target bitrate for the selected transcode tier, in bits per second.</summary>
    public long? TargetBitrateBps { get; init; }

    /// <summary>Returns a text form without the stream URL.</summary>
    /// <returns>The identifying members of the response.</returns>
    public override string ToString()
        => $"{nameof(PlaybackInfoResponse)} {{ {nameof(ItemId)} = {ItemId}, {nameof(Method)} = {Method}, "
            + $"{nameof(ExpiresAt)} = {ExpiresAt:O}, {nameof(SessionId)} = {SessionId}, {nameof(StreamUrl)} = *** }}";
}
