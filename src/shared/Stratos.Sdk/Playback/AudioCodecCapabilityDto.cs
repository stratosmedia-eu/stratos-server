// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>One audio codec a device plays, as part of <see cref="DeviceCapabilitiesDto"/>.</summary>
/// <param name="Codec">The codec, as its lowercase FFmpeg name.</param>
/// <param name="MaxChannels">The most channels the device plays in this codec. Omitted when not known.</param>
/// <param name="Passthrough">
/// <c>true</c> when the device does not decode the codec but passes it to its audio output (a TV or receiver over
/// HDMI); it then counts only while <see cref="DeviceCapabilitiesDto.Passthrough"/> is on.
/// </param>
public sealed record AudioCodecCapabilityDto(string Codec, int? MaxChannels = null, bool Passthrough = false);
