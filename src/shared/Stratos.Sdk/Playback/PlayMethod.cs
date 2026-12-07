// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Playback;

/// <summary>
/// How the server delivers an item to a device. The server picks the first one the device can handle.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PlayMethod>))]
public enum PlayMethod
{
    /// <summary>The original file is sent unchanged.</summary>
    DirectPlay,

    /// <summary>The streams are copied into another container without re-encoding video.</summary>
    DirectStream,

    /// <summary>Video, audio, or both are re-encoded.</summary>
    Transcode,
}
