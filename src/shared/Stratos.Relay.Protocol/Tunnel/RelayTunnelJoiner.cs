// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>The server's side of a tunnel (<c>TUNNEL.md</c> section 3.5): one data connection that joins a tunnel the relay announced.</summary>
public static class RelayTunnelJoiner
{
    /// <summary>
    /// Joins a tunnel after a <see cref="TunnelOpen"/> the server accepts. Call it only for a tunnel the server decided to
    /// take (its key list, its limits, the relay's selected capabilities); the join secret is single use and valid for the
    /// relay's join timeout. The stream is not yet trustworthy: the server runs TLS 1.3 over it and checks the device.
    /// </summary>
    /// <param name="dataUri">The relay's data endpoint (<see cref="TunnelProtocol.DataUri"/>).</param>
    /// <param name="relayId">The relay ID: the host name the server dials and TLS verifies; a hello that names another relay is refused.</param>
    /// <param name="open">The relay's <see cref="TunnelOpen"/>.</param>
    /// <param name="accessSecret">The relay's shared secret, or <c>null</c> for a public relay.</param>
    /// <param name="configureSocket">Changes to the socket's options (for example a certificate check), or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the set-up.</param>
    /// <returns>The ready tunnel, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public static Task<RelayOutcome<RelayTunnel>> JoinAsync(
        Uri dataUri,
        string relayId,
        TunnelOpen open,
        RelayAccessSecret? accessSecret,
        Action<ClientWebSocketOptions>? configureSocket,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (!RelayIds.IsValid(relayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(relayId));
        }

        return TunnelDial.OpenAsync(
            dataUri,
            configureSocket,
            hello =>
            {
                if (!string.Equals(hello.RelayId, relayId, StringComparison.Ordinal))
                {
                    return (null, new(RelayErrorCodes.WrongRelay, "The hello names another relay than the one the server connected to."));
                }

                if (!RelayEncoding.TryDecodeExact(hello.Nonce, RelayProtocol.NonceBytes, out var nonce))
                {
                    return (null, new(RelayErrorCodes.Malformed, "The hello is not valid."));
                }

                var access = accessSecret is null ? null : RelayEncoding.Encode(accessSecret.ComputeProof(relayId, nonce));
                return (TunnelMessageWriter.Write(new ServerJoin(open.Tunnel, open.Join) { Access = access }), null);
            },
            expectedTunnel: open.Tunnel,
            cancellationToken);
    }
}
