// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>The outcome class of FFmpeg discovery.</summary>
public enum FfmpegStatus
{
    /// <summary>FFmpeg and ffprobe were found and both answered <c>-version</c>.</summary>
    Available,

    /// <summary>No FFmpeg was found at any of the places searched.</summary>
    NotFound,

    /// <summary>A location was given or found, but it does not hold a working FFmpeg and ffprobe.</summary>
    Unusable,
}
