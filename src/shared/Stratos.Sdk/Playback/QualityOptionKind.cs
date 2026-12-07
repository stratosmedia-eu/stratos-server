// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Playback;

/// <summary>What a quality step of <see cref="QualityOptionDto"/> asks of the server.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<QualityOptionKind>))]
public enum QualityOptionKind
{
    /// <summary>No cap of its own: the device profile and the connection decide.</summary>
    Auto,

    /// <summary>The file as it is: capped at the file's own bitrate, so a device that can play it gets it unchanged.</summary>
    Original,

    /// <summary>A transcode step: the picture is not larger than <see cref="QualityOptionDto.Height"/> and the bitrate not above <see cref="QualityOptionDto.MaxBitrate"/>.</summary>
    Cap,
}
