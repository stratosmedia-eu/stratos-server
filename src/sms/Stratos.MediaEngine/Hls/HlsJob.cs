// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Hls;

/// <summary>One FFmpeg run of an HLS session (STR-03): the file, the plan, and where the run starts.</summary>
/// <param name="Input">The file to read.</param>
/// <param name="Decision">The plan from the playback decision (STR-02): streams, copy or re-encode, limits.</param>
/// <param name="WorkDirectory">The session's directory; the playlist, <c>init.mp4</c> and the segments go there.</param>
/// <param name="StartSegment">The first segment this run writes; it starts reading the file at its time.</param>
/// <param name="SegmentMs">The length of a segment.</param>
/// <param name="ToneMapHdr">Whether a video transcode must tone-map HDR to SDR for this device.</param>
/// <param name="SourceAudioChannels">The channels of the chosen audio stream, or <c>null</c> when unknown.</param>
/// <param name="Hardware">The GPU that encodes the video (and maybe decodes it), or <c>null</c> for <c>libx264</c> on the CPU.</param>
/// <param name="SourceVideoBitrate">The source video's bitrate in bits per second, or <c>null</c> when unknown; a transcode never aims above it.</param>
/// <param name="SourceVideoHeight">The source picture's height in pixels, or <c>null</c> when unknown; picks the transcode's bitrate step.</param>
public sealed record HlsJob(
    MediaInput Input,
    PlaybackDecision Decision,
    string WorkDirectory,
    int StartSegment,
    long SegmentMs,
    bool ToneMapHdr,
    int? SourceAudioChannels,
    HlsHardware? Hardware = null,
    long? SourceVideoBitrate = null,
    int? SourceVideoHeight = null);
