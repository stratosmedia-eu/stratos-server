// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Querying/AllThemeMediaResult.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The three theme results of <c>/Items/{id}/ThemeMedia</c>.</summary>
/// <param name="ThemeVideosResult">Theme videos.</param>
/// <param name="ThemeSongsResult">Theme songs.</param>
/// <param name="SoundtrackSongsResult">Soundtrack songs.</param>
internal sealed record AllThemeMediaResult(ThemeMediaResult ThemeVideosResult, ThemeMediaResult ThemeSongsResult, ThemeMediaResult SoundtrackSongsResult);
