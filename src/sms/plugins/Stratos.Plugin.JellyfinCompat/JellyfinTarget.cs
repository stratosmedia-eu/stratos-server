// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat;

/// <summary>The one Jellyfin server version this plugin imitates (DECISIONS.md D-04, "pinned target").</summary>
/// <remarks>
/// Raising it is a task of its own: fetch the new upstream commit, run
/// <c>scripts/jfc/extract-jellyfin-routes.py</c>, and review what changed in the routes and models.
/// </remarks>
public static class JellyfinTarget
{
    /// <summary>The version reported to clients: the one of the pinned <c>upstream/jellyfin</c> checkout (the latest stable release, not the development line).</summary>
    public const string Version = "12.4.0";

    /// <summary>The pinned commit of <c>upstream/jellyfin</c> the routes and models were taken from.</summary>
    public const string Commit = "83d0d0e";
}
