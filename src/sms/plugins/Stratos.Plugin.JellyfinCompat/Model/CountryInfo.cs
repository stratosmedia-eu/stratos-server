// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Globalization/CountryInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A country the apps can offer.</summary>
/// <param name="Name">The ISO 3166-1 alpha-2 code.</param>
/// <param name="DisplayName">The name to show.</param>
/// <param name="TwoLetterISORegionName">The ISO 3166-1 alpha-2 code.</param>
/// <param name="ThreeLetterISORegionName">The ISO 3166-1 alpha-3 code.</param>
internal sealed record CountryInfo(string Name, string DisplayName, string TwoLetterISORegionName, string ThreeLetterISORegionName);
