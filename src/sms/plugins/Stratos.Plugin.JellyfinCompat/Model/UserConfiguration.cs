// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record with the upstream defaults, enums as text, the cast receiver left out, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Configuration/UserConfiguration.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A Jellyfin user's playback preferences, with Jellyfin's defaults. Stratos keeps these per profile later (PROF); for now the defaults.</summary>
internal sealed record UserConfiguration
{
    /// <summary>Gets the preferred audio language, or <c>null</c>.</summary>
    public string? AudioLanguagePreference { get; init; }

    /// <summary>Gets a value indicating whether the default audio track is played.</summary>
    public bool PlayDefaultAudioTrack { get; init; } = true;

    /// <summary>Gets the preferred subtitle language, or <c>null</c>.</summary>
    public string? SubtitleLanguagePreference { get; init; }

    /// <summary>Gets a value indicating whether missing episodes are shown.</summary>
    public bool DisplayMissingEpisodes { get; init; }

    /// <summary>Gets the grouped folders.</summary>
    public IReadOnlyList<Guid> GroupedFolders { get; init; } = [];

    /// <summary>Gets the subtitle mode, as Jellyfin's enum name.</summary>
    public string SubtitleMode { get; init; } = "Default";

    /// <summary>Gets a value indicating whether the collections view is shown.</summary>
    public bool DisplayCollectionsView { get; init; }

    /// <summary>Gets a value indicating whether a local password is allowed.</summary>
    public bool EnableLocalPassword { get; init; }

    /// <summary>Gets the order of the library views.</summary>
    public IReadOnlyList<Guid> OrderedViews { get; init; } = [];

    /// <summary>Gets the libraries left out of "latest".</summary>
    public IReadOnlyList<Guid> LatestItemsExcludes { get; init; } = [];

    /// <summary>Gets the libraries left out of "my media".</summary>
    public IReadOnlyList<Guid> MyMediaExcludes { get; init; } = [];

    /// <summary>Gets a value indicating whether played items are hidden in "latest".</summary>
    public bool HidePlayedInLatest { get; init; } = true;

    /// <summary>Gets a value indicating whether audio choices are remembered.</summary>
    public bool RememberAudioSelections { get; init; } = true;

    /// <summary>Gets a value indicating whether subtitle choices are remembered.</summary>
    public bool RememberSubtitleSelections { get; init; } = true;

    /// <summary>Gets a value indicating whether the next episode plays by itself.</summary>
    public bool EnableNextEpisodeAutoPlay { get; init; } = true;
}
