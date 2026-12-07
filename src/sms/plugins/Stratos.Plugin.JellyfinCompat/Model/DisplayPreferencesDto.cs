// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, the properties the start-up screens read, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Dto/DisplayPreferencesDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>How an app shows a screen or a library: sort order, view type, and the app's own keys (<see cref="CustomPrefs"/>).</summary>
/// <param name="Id">The id the app asked for ("usersettings", or a view's display preferences id).</param>
/// <param name="CustomPrefs">The app's own keys and values; Jellyfin web and Android TV keep their home rows and skip lengths here.</param>
internal sealed record DisplayPreferencesDto(string Id, IReadOnlyDictionary<string, string?> CustomPrefs)
{
    /// <summary>Gets the type of the view.</summary>
    public string ViewType { get; init; } = string.Empty;

    /// <summary>Gets the field the items are sorted by.</summary>
    public string SortBy { get; init; } = "SortName";

    /// <summary>Gets the sort direction: "Ascending" or "Descending".</summary>
    public string SortOrder { get; init; } = "Ascending";

    /// <summary>Gets a value indicating whether the app should remember the index.</summary>
    public bool RememberIndexing { get; init; }

    /// <summary>Gets a value indicating whether the app should remember the sorting.</summary>
    public bool RememberSorting { get; init; }

    /// <summary>Gets the scroll direction: "Horizontal" or "Vertical".</summary>
    public string ScrollDirection { get; init; } = "Horizontal";

    /// <summary>Gets a value indicating whether backdrops are shown.</summary>
    public bool ShowBackdrop { get; init; } = true;

    /// <summary>Gets a value indicating whether the sidebar is shown.</summary>
    public bool ShowSidebar { get; init; }
}
