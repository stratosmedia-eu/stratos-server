// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Globalization/LocalizationOption.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A display language of the server's own screens.</summary>
/// <param name="Name">The name to show.</param>
/// <param name="Value">The culture code.</param>
internal sealed record LocalizationOption(string Name, string Value);
