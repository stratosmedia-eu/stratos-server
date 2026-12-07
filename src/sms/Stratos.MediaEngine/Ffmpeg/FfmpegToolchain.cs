// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>A working FFmpeg and ffprobe pair.</summary>
/// <param name="FfmpegPath">The FFmpeg executable.</param>
/// <param name="FfprobePath">The ffprobe executable.</param>
/// <param name="Source">Where it was found: <c>configuration</c>, <c>environment</c>, <c>bundled</c>, or <c>path</c>.</param>
/// <param name="Version">The FFmpeg version string, such as <c>6.1.1-3ubuntu5</c>.</param>
/// <param name="Capabilities">The encoders, decoders, and hardware acceleration methods.</param>
public sealed record FfmpegToolchain(
    string FfmpegPath,
    string FfprobePath,
    string Source,
    string Version,
    FfmpegCapabilities Capabilities);
