// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>The stream types of an FFmpeg stream specifier (<c>0:v</c>, <c>0:a:1</c>).</summary>
public enum StreamKind
{
    /// <summary>Video (<c>v</c>), including attached pictures such as cover art.</summary>
    Video,

    /// <summary>Audio (<c>a</c>).</summary>
    Audio,

    /// <summary>Subtitles (<c>s</c>).</summary>
    Subtitle,
}
