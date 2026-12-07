// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Streaming.Hls;

/// <summary>The <c>Stratos:Hls</c> section: the remux and transcode sessions (STR-03).</summary>
internal sealed class HlsOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Hls";

    /// <summary>Gets or sets the length of a segment in seconds (2 to 30). Default 6.</summary>
    public int SegmentSeconds { get; set; } = 6;

    /// <summary>
    /// Gets or sets after how many seconds without a request a session is stopped and its files deleted. Default 600
    /// (10 minutes): a player that stays paused longer asks for playback info again.
    /// </summary>
    public int IdleTimeoutSeconds { get; set; } = 600;

    /// <summary>Gets or sets how long a request waits for a segment FFmpeg is still writing, in seconds. Default 30.</summary>
    public int SegmentWaitSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many segments ahead of the last finished one a request may be before the session starts FFmpeg
    /// again at that segment (a seek). Default 4.
    /// </summary>
    public int MaxSegmentsAhead { get; set; } = 4;

    /// <summary>Gets or sets the most sessions at once on the server. Default 8; FFmpeg's own pool limits the runs as well.</summary>
    public int MaxSessions { get; set; } = 8;
}
