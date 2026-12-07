// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Playback;

/// <summary>The dynamic range format of a video stream.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<HdrFormat>))]
public enum HdrFormat
{
    /// <summary>Standard dynamic range.</summary>
    Sdr,

    /// <summary>HDR10 (static metadata).</summary>
    Hdr10,

    /// <summary>HDR10+ (dynamic metadata).</summary>
    Hdr10Plus,

    /// <summary>Hybrid Log-Gamma.</summary>
    Hlg,

    /// <summary>Dolby Vision.</summary>
    DolbyVision,
}
