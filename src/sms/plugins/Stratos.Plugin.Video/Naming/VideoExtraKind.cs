// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: the Video plugin's own enum: no ThemeSong (audio), Unknown renamed Other, Short renamed ShortFilm, 2026-10-11.
// Derived from: jellyfin/MediaBrowser.Model/Entities/ExtraType.cs @ 83d0d0e

namespace Stratos.Plugin.Video.Naming;

/// <summary>The kind of a bonus video that is not an item of its own (a trailer, a featurette, a sample).</summary>
public enum VideoExtraKind
{
    /// <summary>A bonus video without a more specific kind (<c>extras</c>, <c>other</c>).</summary>
    Other,

    /// <summary>A trailer.</summary>
    Trailer,

    /// <summary>A background video for a menu or screen (<c>backdrops</c>).</summary>
    ThemeVideo,

    /// <summary>A behind-the-scenes video.</summary>
    BehindTheScenes,

    /// <summary>A deleted scene.</summary>
    DeletedScene,

    /// <summary>An interview.</summary>
    Interview,

    /// <summary>A scene from the film.</summary>
    Scene,

    /// <summary>A sample cut from the main file by a release group.</summary>
    Sample,

    /// <summary>A short film.</summary>
    ShortFilm,

    /// <summary>A featurette.</summary>
    Featurette,

    /// <summary>A clip.</summary>
    Clip,
}
