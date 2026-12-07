// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>What the device's and the server's data connections share: dial, read the hello, send the answer, wait for <see cref="TunnelReady"/>.</summary>
internal static class TunnelDial
{
    /// <summary>Opens a data connection and runs its control phase.</summary>
    /// <param name="dataUri">The relay's data endpoint.</param>
    /// <param name="configureSocket">Changes to the socket's options (a certificate pin), or <c>null</c>.</param>
    /// <param name="answer">Builds the answer to the hello, or returns the refusal.</param>
    /// <param name="expectedTunnel">The tunnel ID the ready must name, or <c>null</c> to take the one the relay names.</param>
    /// <param name="cancellationToken">Token to cancel the set-up.</param>
    /// <returns>The tunnel, or the refusal.</returns>
    public static async Task<RelayOutcome<RelayTunnel>> OpenAsync(
        Uri dataUri,
        Action<ClientWebSocketOptions>? configureSocket,
        Func<RelayHello, (byte[]? Answer, RelayError? Error)> answer,
        string? expectedTunnel,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataUri);
        var socket = new ClientWebSocket();
        var handedOver = false;
        try
        {
            socket.Options.AddSubProtocol(RelayProtocol.SubProtocol);
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(RelayProtocol.KeepAliveIntervalSeconds);
            socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(RelayProtocol.KeepAliveTimeoutSeconds);
            configureSocket?.Invoke(socket.Options);
            await socket.ConnectAsync(dataUri, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(socket.SubProtocol, RelayProtocol.SubProtocol, StringComparison.Ordinal))
            {
                return await FailAsync(socket, new(RelayErrorCodes.UnsupportedVersion, "The relay does not speak this protocol version."), cancellationToken).ConfigureAwait(false);
            }

            var (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            if (message is null || !RelayMessageReader.TryReadHello(message, out var hello, out error))
            {
                return await FailAsync(socket, error, cancellationToken).ConfigureAwait(false);
            }

            var (reply, refusal) = answer(hello);
            if (reply is null)
            {
                return await FailAsync(socket, refusal, cancellationToken).ConfigureAwait(false);
            }

            await RelayWire.SendAsync(socket, reply, cancellationToken).ConfigureAwait(false);
            (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            if (message is not null && RelayMessageReader.TryReadError(message, out var relayError, out _))
            {
                // The relay's own text never reaches the caller (D-32); only a known code does.
                return new(null, new(RelayErrorCodes.Normalize(relayError.Code), "The relay refused the tunnel."));
            }

            if (message is null || !TunnelMessageReader.TryReadTunnelReady(message, out var ready, out error))
            {
                return await FailAsync(socket, error, cancellationToken).ConfigureAwait(false);
            }

            if (expectedTunnel is not null && !string.Equals(ready.Tunnel, expectedTunnel, StringComparison.Ordinal))
            {
                return await FailAsync(socket, new(RelayErrorCodes.UnexpectedMessage, "The relay names another tunnel."), cancellationToken).ConfigureAwait(false);
            }

            handedOver = true;
            return new(new RelayTunnel(ready.Tunnel, new TunnelStream(socket, ready.Tunnel)), null);
        }
        finally
        {
            if (!handedOver)
            {
                socket.Dispose();
            }
        }
    }

    private static async Task<RelayOutcome<RelayTunnel>> FailAsync(ClientWebSocket socket, RelayError? error, CancellationToken cancellationToken)
    {
        error ??= new(TunnelCloseReasons.Closed, "The relay closed the connection.");
        if (error.Code != TunnelCloseReasons.Closed)
        {
            await RelayWire.RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        return new(null, error);
    }
}
