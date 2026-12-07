// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>The limits of the FFmpeg runner: the run-time keys of the <c>Ffmpeg</c> configuration section.</summary>
/// <remarks>The section also holds where FFmpeg is (<c>FfmpegOptions</c>). Values below 1 count as 1.</remarks>
public sealed class FfmpegRunnerOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Ffmpeg";

    /// <summary>Gets or sets how many probes (ffprobe, single images) run at the same time. Default 4; the rest wait.</summary>
    public int MaxParallelProbes { get; set; } = 4;

    /// <summary>Gets or sets how many transcodes and remuxes run at the same time. Default 4; the rest wait.</summary>
    public int MaxParallelTranscodes { get; set; } = 4;

    /// <summary>Gets or sets the time limit of a probe, in seconds. Default 120 (a slow network share can make a probe take long).</summary>
    public int ProbeTimeoutSeconds { get; set; } = 120;

    /// <summary>Gets or sets the time limit of a transcode, in seconds. Default 0: none, because a transcode for playback runs as long as the playback.</summary>
    public int TranscodeTimeoutSeconds { get; set; }
}
