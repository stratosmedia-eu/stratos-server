// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Decisions;

/// <summary>
/// How an item is played on a device (STR-02): direct play, or the plan for a remux or transcode that the HLS sessions
/// (STR-03) carry out.
/// </summary>
/// <param name="Method">Direct play, direct stream (video copied), or transcode (video re-encoded).</param>
/// <param name="Reasons">Why direct play was not chosen, as <see cref="PlaybackReasons"/> codes; empty for direct play.</param>
/// <param name="VideoStreamIndex">The video stream played, or <c>null</c> for audio only.</param>
/// <param name="AudioStreamIndex">The audio stream played, or <c>null</c> when the file has none.</param>
/// <param name="SubtitleStreamIndex">The subtitle stream chosen, or <c>null</c> for none.</param>
/// <param name="Video">What happens to the video stream in a remux or transcode; <see cref="StreamAction.None"/> for direct play.</param>
/// <param name="Audio">What happens to the audio stream in a remux or transcode; <see cref="StreamAction.None"/> for direct play.</param>
/// <param name="VideoCodec">The video codec sent: the file's when copied, the target when transcoded; <c>null</c> without video.</param>
/// <param name="AudioCodec">The audio codec sent: the file's when copied, the target when transcoded; <c>null</c> without audio.</param>
/// <param name="BurnInSubtitles">Whether the chosen subtitle is drawn into the video (only with a video transcode).</param>
/// <param name="MaxWidth">The largest width of a transcoded video, or <c>null</c> for no limit.</param>
/// <param name="MaxHeight">The largest height of a transcoded video, or <c>null</c> for no limit.</param>
/// <param name="MaxBitrate">The overall bitrate cap of this playback in bits per second, or <c>null</c> for none.</param>
/// <param name="MaxAudioChannels">The most audio channels the device takes, or <c>null</c> for no limit.</param>
public sealed record PlaybackDecision(
    PlayMethod Method,
    IReadOnlyList<string> Reasons,
    int? VideoStreamIndex,
    int? AudioStreamIndex,
    int? SubtitleStreamIndex,
    StreamAction Video,
    StreamAction Audio,
    string? VideoCodec,
    string? AudioCodec,
    bool BurnInSubtitles,
    int? MaxWidth,
    int? MaxHeight,
    long? MaxBitrate,
    int? MaxAudioChannels)
{
    /// <summary>Gets the selected quality tier for a video transcode.</summary>
    public string? Quality { get; init; }

    /// <summary>Gets the target bitrate for the selected quality tier.</summary>
    public long? TargetBitrateBps { get; init; }

    /// <summary>Gets whether the transcode must convert HDR video to SDR for the selected device.</summary>
    public bool ToneMapHdr { get; init; }
}
