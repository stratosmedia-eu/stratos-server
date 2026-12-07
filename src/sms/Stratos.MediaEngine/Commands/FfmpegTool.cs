// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>The two programs of the FFmpeg toolchain the runner starts.</summary>
public enum FfmpegTool
{
    /// <summary><c>ffmpeg</c>: decodes, filters, encodes, writes.</summary>
    Ffmpeg,

    /// <summary><c>ffprobe</c>: reads what a file contains.</summary>
    Ffprobe,
}
