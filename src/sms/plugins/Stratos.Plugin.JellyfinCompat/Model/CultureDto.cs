// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Globalization/CultureDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A language the apps can offer.</summary>
/// <param name="Name">The name (the English name of the language).</param>
/// <param name="DisplayName">The name to show.</param>
/// <param name="TwoLetterISOLanguageName">The ISO 639-1 code.</param>
/// <param name="ThreeLetterISOLanguageNames">The ISO 639-2 codes.</param>
internal sealed record CultureDto(string Name, string DisplayName, string TwoLetterISOLanguageName, IReadOnlyList<string> ThreeLetterISOLanguageNames)
{
    /// <summary>Gets the first three-letter code, or <c>null</c>.</summary>
    public string? ThreeLetterISOLanguageName => ThreeLetterISOLanguageNames.Count > 0 ? ThreeLetterISOLanguageNames[0] : null;
}
