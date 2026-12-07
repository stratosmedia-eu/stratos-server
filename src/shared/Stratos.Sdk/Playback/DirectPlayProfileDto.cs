// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// One combination of container and codecs a device plays without help from the server.
/// </summary>
/// <param name="Containers">The container formats, as lowercase FFmpeg names (<c>mkv</c>, <c>mp4</c>).</param>
/// <param name="VideoCodecs">The video codecs playable inside those containers. Empty for audio-only profiles.</param>
/// <param name="AudioCodecs">The audio codecs playable inside those containers.</param>
public sealed record DirectPlayProfileDto(
    IReadOnlyList<string> Containers,
    IReadOnlyList<string> VideoCodecs,
    IReadOnlyList<string> AudioCodecs);
