// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Playback;

/// <summary>
/// A profile's or the server's playback choices, passed to the playback decision next to the device profile
/// (SEAMS-01, owner request R24).
/// </summary>
/// <param name="ForceTranscode">Transcode even when the device could play the file directly.</param>
/// <param name="PreferredVideoCodec">The codec to transcode to (for example <c>hevc</c>, <c>av1</c>), or <c>null</c> for the server's choice.</param>
/// <param name="MaxBitrate">The highest bit rate in bits per second, or <c>null</c> for no limit beyond the device's.</param>
/// <remarks>Nothing reads it yet: the streaming card that adds the choices does.</remarks>
public sealed record PlaybackPreferences(bool ForceTranscode, string? PreferredVideoCodec, long? MaxBitrate)
{
    /// <summary>Gets the choices when nobody set any: direct play where possible, no codec preference, no limit.</summary>
    public static PlaybackPreferences Default { get; } = new(false, null, null);
}
