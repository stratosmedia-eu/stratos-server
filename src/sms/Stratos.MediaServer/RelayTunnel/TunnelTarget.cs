// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>Which of the server's HTTP ports a tunnel stands for; the device picks it with the TLS server name (<c>TUNNEL.md</c> 4.3).</summary>
internal enum TunnelTarget
{
    /// <summary>The Stratos API and apps: the media port. Every server name but the Jellyfin one.</summary>
    Media = 0,

    /// <summary>The Jellyfin-compatible API (D-04), on its own port; server name <see cref="TunnelAddresses.JellyfinServerName"/>.</summary>
    JellyfinCompat = 1,
}
