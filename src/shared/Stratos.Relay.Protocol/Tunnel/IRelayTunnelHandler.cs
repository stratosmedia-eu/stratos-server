// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// What a server does with the tunnels a relay announces (<see cref="RelayServerConnection"/>, <c>TUNNEL.md</c> section 6.2).
/// Called only when the relay announced <see cref="RelayCapabilities.MediaRelay"/>, the server's owner allowed it on this
/// relay, and the device key is on the server's allowed list; every other <c>tunnel.open</c> is refused before it gets here.
/// </summary>
public interface IRelayTunnelHandler
{
    /// <summary>
    /// A device asks for a tunnel. Decide quickly (the server's own limits), then either refuse with
    /// <see cref="RelayServerConnection.SendAsync(TunnelRefuse, CancellationToken)"/> or join with
    /// <see cref="RelayServerConnection.JoinAsync"/>. Calls come on the signaling receive loop, one at a time: start the join
    /// and the TLS handshake in the background rather than awaiting them here.
    /// </summary>
    /// <param name="open">The tunnel ID, the device key the relay claims, and the join secret.</param>
    /// <param name="cancellationToken">Token that ends with the signaling connection.</param>
    /// <returns>A task that completes when the decision is made.</returns>
    ValueTask OnTunnelOpenAsync(TunnelOpen open, CancellationToken cancellationToken);
}
