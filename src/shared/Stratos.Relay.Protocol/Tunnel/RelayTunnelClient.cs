// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>The device's side of a tunnel (<c>TUNNEL.md</c> section 3): one data connection, one <c>client.tunnel</c>, one stream.</summary>
public static class RelayTunnelClient
{
    /// <summary>
    /// Opens a tunnel to a server through a relay that offers the media relay. The relay answers
    /// <see cref="RelayErrorCodes.NotAvailable"/> when the server is not registered there, the operator does not offer it the
    /// media relay, the server does not allow this device's key, or the server declined; the cases are not told apart.
    /// </summary>
    /// <param name="dataUri">The relay's data endpoint, <c>wss://&lt;relay ID&gt;/relay/tunnel</c> (<see cref="TunnelProtocol.DataUri"/>).</param>
    /// <param name="relayId">The relay ID the device signs for: the host name it dials and TLS verifies.</param>
    /// <param name="deviceKey">The device's Ed25519 key. It signs the tunnel request only, and is never exported.</param>
    /// <param name="serverId">The server to reach.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <param name="accessSecret">The relay's shared secret, or <c>null</c> for a public relay.</param>
    /// <param name="configureSocket">Changes to the socket's options (for example a certificate check), or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the set-up.</param>
    /// <returns>The ready tunnel, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public static Task<RelayOutcome<RelayTunnel>> OpenAsync(
        Uri dataUri,
        string relayId,
        Key deviceKey,
        Guid serverId,
        TimeProvider? timeProvider,
        RelayAccessSecret? accessSecret,
        Action<ClientWebSocketOptions>? configureSocket,
        CancellationToken cancellationToken)
    {
        return OpenAsync(
            dataUri,
            new RelayConnectSigner(deviceKey, relayId, timeProvider ?? TimeProvider.System, accessSecret),
            serverId,
            configureSocket,
            cancellationToken);
    }

    /// <summary>
    /// Opens a tunnel with a signer that was made for the relay (for a device key kept in a secure store, see
    /// <see cref="RelayConnectSigner"/>). The refusals are those of the overload with a key.
    /// </summary>
    /// <param name="dataUri">The relay's data endpoint, <c>wss://&lt;relay ID&gt;/relay/tunnel</c> (<see cref="TunnelProtocol.DataUri"/>).</param>
    /// <param name="signer">The signer for this relay: it knows the relay ID the device signs for and the device key.</param>
    /// <param name="serverId">The server to reach.</param>
    /// <param name="configureSocket">Changes to the socket's options (for example a certificate check), or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the set-up.</param>
    /// <returns>The ready tunnel, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public static Task<RelayOutcome<RelayTunnel>> OpenAsync(
        Uri dataUri,
        RelayConnectSigner signer,
        Guid serverId,
        Action<ClientWebSocketOptions>? configureSocket,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signer);
        return TunnelDial.OpenAsync(
            dataUri,
            configureSocket,
            hello => signer.TryAnswerTunnel(hello, serverId, out var request, out var error, cancellationToken)
                ? (TunnelMessageWriter.Write(request), null)
                : (null, error),
            expectedTunnel: null,
            cancellationToken);
    }
}
