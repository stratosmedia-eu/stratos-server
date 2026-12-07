// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Lyrics;

/// <summary>Where a track's lyrics came from, in the order they are looked for. Stored as camelCase text.</summary>
public enum LyricsSource
{
    /// <summary>A <c>.lrc</c> (or <c>.txt</c>) file next to the track, with the track's name.</summary>
    Sidecar,

    /// <summary>The track's own tags (<c>LYRICS</c>, <c>USLT</c>, <c>©lyr</c>).</summary>
    Embedded,

    /// <summary>LRCLIB (lrclib.net), when the server admin has switched it on.</summary>
    Lrclib,

    /// <summary>Nobody had lyrics; remembered so LRCLIB is not asked again soon.</summary>
    None,
}
