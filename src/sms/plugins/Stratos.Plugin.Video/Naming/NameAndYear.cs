// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: record struct, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Video/CleanDateTimeResult.cs @ 83d0d0e

namespace Stratos.Plugin.Video.Naming;

/// <summary>A cleaned name and the year that was in it.</summary>
/// <param name="Name">The name, without the year.</param>
/// <param name="Year">The year, or <c>null</c> when the name had none.</param>
internal readonly record struct NameAndYear(string Name, int? Year);
