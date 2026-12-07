// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// What the device itself reports it decodes, measured by the app (on Android from its decoder list and display).
/// Sent next to the device profile; the server plays nothing directly that exceeds either of them.
/// </summary>
/// <remarks>
/// <para>
/// Every part is optional. An empty list or a <c>null</c> means "not reported": the server then keeps the device
/// profile's value. A reported list is complete: a codec the profile names but the list leaves out is treated as not
/// decodable on this device.
/// </para>
/// <para>
/// The server never widens the profile with it: it takes the smaller of each limit, and the codecs and HDR formats
/// both of them name.
/// </para>
/// </remarks>
public sealed record DeviceCapabilitiesDto
{
    /// <summary>
    /// The video codecs the device decodes, each with its limits (a level in FFmpeg's numbering, profile names as
    /// FFmpeg reports them, <see cref="CodecLimitDto.MaxBitDepth"/> 10 for a 10-bit decoder).
    /// </summary>
    public IReadOnlyList<CodecLimitDto> VideoCodecs { get; init => field = value ?? []; } = [];

    /// <summary>The audio codecs the device decodes or passes through, each with its channel limit.</summary>
    public IReadOnlyList<AudioCodecCapabilityDto> AudioCodecs { get; init => field = value ?? []; } = [];

    /// <summary>
    /// The HDR formats the device decodes and its display shows. <c>null</c> when not reported; empty when the display
    /// shows SDR only.
    /// </summary>
    public IReadOnlyList<HdrFormat>? HdrFormats { get; init; }

    /// <summary>
    /// Gets a value indicating whether the player sends compressed audio to the output for this playback. When
    /// <c>false</c>, the entries of <see cref="AudioCodecs"/> marked as passthrough are ignored (for example while a
    /// sound feature needs decoded audio).
    /// </summary>
    public bool Passthrough { get; init; }
}
