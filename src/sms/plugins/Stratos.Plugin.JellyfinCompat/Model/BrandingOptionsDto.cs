// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-11.
// Derived from: jellyfin/MediaBrowser.Model/Branding/BrandingOptionsDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>What a Jellyfin client shows on its login screen.</summary>
/// <param name="LoginDisclaimer">A text below the login form, if any.</param>
/// <param name="CustomCss">Extra CSS for Jellyfin's web client, if any.</param>
/// <param name="SplashscreenEnabled">Whether the server offers a splash screen image.</param>
internal sealed record BrandingOptionsDto(string? LoginDisclaimer, string? CustomCss, bool SplashscreenEnabled);
