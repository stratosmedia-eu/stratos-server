// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>What the FFmpeg build can do, read from its own output.</summary>
/// <param name="Encoders">The names of the encoders (<c>libx264</c>, <c>hevc_nvenc</c>, <c>aac</c>, …).</param>
/// <param name="Decoders">The names of the decoders (<c>h264</c>, <c>hevc</c>, <c>av1</c>, …).</param>
/// <param name="HwAccels">The hardware acceleration methods (<c>vaapi</c>, <c>cuda</c>, …), in the order FFmpeg lists them.</param>
public sealed record FfmpegCapabilities(
    IReadOnlySet<string> Encoders,
    IReadOnlySet<string> Decoders,
    IReadOnlyList<string> HwAccels)
{
    /// <summary>Gets a value indicating whether this build has the encoder.</summary>
    /// <param name="name">The encoder name as FFmpeg lists it.</param>
    /// <returns><c>true</c> when the encoder exists.</returns>
    public bool CanEncode(string name) => Encoders.Contains(name);

    /// <summary>Gets a value indicating whether this build has the decoder.</summary>
    /// <param name="name">The decoder name as FFmpeg lists it.</param>
    /// <returns><c>true</c> when the decoder exists.</returns>
    public bool CanDecode(string name) => Decoders.Contains(name);
}
