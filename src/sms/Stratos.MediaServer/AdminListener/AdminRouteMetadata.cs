// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.AdminListener;

/// <summary>Marks an endpoint of the server administration: it answers only on the administration port (DECISIONS.md D-37).</summary>
internal sealed class AdminRouteMetadata
{
    /// <summary>Gets the one instance; the marker carries no data.</summary>
    public static AdminRouteMetadata Instance { get; } = new();

    private AdminRouteMetadata()
    {
    }
}
