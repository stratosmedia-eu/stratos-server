// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>The pools of the concurrency limit: short reads and long encodes wait separately, so a scan never waits behind playback.</summary>
public enum FfmpegJobKind
{
    /// <summary>A short read of a file: ffprobe, or FFmpeg taking one image. Limited by <c>Ffmpeg:MaxParallelProbes</c>.</summary>
    Probe,

    /// <summary>A long encode or remux, usually for playback. Limited by <c>Ffmpeg:MaxParallelTranscodes</c>.</summary>
    Transcode,
}
