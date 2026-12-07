// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>How far a compat route is.</summary>
internal enum CompatRouteStatus
{
    /// <summary>The route answers as Jellyfin's does, as far as the Stratos core can.</summary>
    Done,

    /// <summary>The route exists so that clients do not fail on it, but its answer is a placeholder.</summary>
    Stub,

    /// <summary>Not a Jellyfin route: the catch-all that records requests for routes the plugin does not have.</summary>
    Fallback,
}
