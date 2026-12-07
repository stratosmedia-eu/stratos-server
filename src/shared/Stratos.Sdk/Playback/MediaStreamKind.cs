// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Playback;

/// <summary>The kind of a stream inside a media file.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<MediaStreamKind>))]
public enum MediaStreamKind
{
    /// <summary>A video stream.</summary>
    Video,

    /// <summary>An audio stream.</summary>
    Audio,

    /// <summary>A subtitle stream, inside the file or in a file next to it.</summary>
    Subtitle,
}
