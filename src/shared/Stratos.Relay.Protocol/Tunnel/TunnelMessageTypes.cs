// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>The message types of the media relay tunnel (<c>TUNNEL.md</c> section 3). A type never changes its meaning.</summary>
public static class TunnelMessageTypes
{
    /// <summary>Device to relay, on a data connection: the signed answer to the hello that asks for a tunnel to one server.</summary>
    public const string ClientTunnel = "client.tunnel";

    /// <summary>Relay to server, on the signaling connection: a device asks for a tunnel; the one-time join secret.</summary>
    public const string TunnelOpen = "tunnel.open";

    /// <summary>Server to relay, on the signaling connection: the server declines the tunnel.</summary>
    public const string TunnelRefuse = "tunnel.refuse";

    /// <summary>Server to relay, on its own data connection: the answer to the hello that joins a tunnel with its secret.</summary>
    public const string ServerJoin = "server.join";

    /// <summary>Relay to both data connections: the ends are paired, the byte phase starts.</summary>
    public const string TunnelReady = "tunnel.ready";

    /// <summary>Relay to a data connection, the last message: why the tunnel ended.</summary>
    public const string TunnelClose = "tunnel.close";
}
