// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat;

/// <summary>Settings of the LAN discovery responder (<c>Plugins:jellyfin_compat:Discovery</c>).</summary>
public sealed class JellyfinDiscoveryOptions
{
    /// <summary>The UDP port Jellyfin clients broadcast their question to.</summary>
    public const int DefaultPort = 7359;

    /// <summary>Gets or sets a value indicating whether the server answers discovery broadcasts.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the UDP port to listen on. Clients only ask on <see cref="DefaultPort"/>; 0 picks a free port (tests).</summary>
    public int Port { get; set; } = DefaultPort;
}
