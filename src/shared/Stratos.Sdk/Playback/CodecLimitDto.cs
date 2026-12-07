// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// The limits of a device for one video codec. A stream beyond any limit is not played directly.
/// </summary>
/// <param name="Codec">The codec the limits apply to, as its lowercase FFmpeg name.</param>
/// <param name="MaxWidth">The largest width, in pixels.</param>
/// <param name="MaxHeight">The largest height, in pixels.</param>
/// <param name="MaxBitDepth">The largest bit depth per color channel.</param>
/// <param name="MaxLevel">The highest codec level, as FFmpeg reports it.</param>
/// <param name="MaxFrameRate">The highest frame rate, in frames per second.</param>
/// <param name="MaxBitrate">The highest bitrate, in bits per second.</param>
/// <param name="Profiles">The codec profiles the device plays. Omitted when every profile works.</param>
public sealed record CodecLimitDto(
    string Codec,
    int? MaxWidth = null,
    int? MaxHeight = null,
    int? MaxBitDepth = null,
    int? MaxLevel = null,
    double? MaxFrameRate = null,
    long? MaxBitrate = null,
    IReadOnlyList<string>? Profiles = null);
