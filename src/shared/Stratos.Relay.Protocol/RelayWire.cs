// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;

namespace Stratos.Relay.Protocol;

/// <summary>Sends and receives whole protocol messages on a WebSocket, never reading more than one byte past the size cap.</summary>
internal static class RelayWire
{
    /// <summary>Receives one message.</summary>
    /// <param name="socket">The socket.</param>
    /// <param name="cancellationToken">Token to cancel the receive (a cancelled receive leaves the socket unusable).</param>
    /// <returns>The message bytes, or a <c>null</c> message when the peer closed; an error for a binary or oversized message.</returns>
    public static async Task<(byte[]? Message, RelayError? Error)> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[RelayProtocol.MaxMessageBytes + 1];
        var count = 0;
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(count), cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return (null, null);
            }

            count += result.Count;
            if (count > RelayProtocol.MaxMessageBytes)
            {
                return (null, new(RelayErrorCodes.TooLarge, "The message is larger than the protocol allows."));
            }

            if (result.EndOfMessage)
            {
                return result.MessageType == WebSocketMessageType.Binary
                    ? (null, new(RelayErrorCodes.Malformed, "The protocol uses text frames only."))
                    : (buffer[..count], null);
            }
        }
    }

    /// <summary>Sends one message as a text frame.</summary>
    /// <param name="socket">The socket.</param>
    /// <param name="message">The UTF-8 bytes.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns>A task that completes when the frame is sent.</returns>
    public static Task SendAsync(WebSocket socket, byte[] message, CancellationToken cancellationToken) =>
        socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);

    /// <summary>Sends an error and closes the output with the close code the spec gives the error.</summary>
    /// <param name="socket">The socket.</param>
    /// <param name="error">The refusal.</param>
    /// <param name="cancellationToken">Token to cancel the close.</param>
    /// <returns>A task that completes when the close frame is sent, or the peer is gone.</returns>
    public static async Task RefuseAsync(WebSocket socket, RelayError error, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(socket, RelayMessageWriter.Write(RelayErrorMessage.From(error)), cancellationToken).ConfigureAwait(false);
            await socket.CloseOutputAsync(CloseStatusFor(error.Code), statusDescription: null, cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException)
        {
            // The peer is gone; there is nobody to tell.
        }
    }

    /// <summary>The WebSocket close code for an error code (PROTOCOL.md, section 6).</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The close status.</returns>
    public static WebSocketCloseStatus CloseStatusFor(string code) => code switch
    {
        RelayErrorCodes.TooLarge => WebSocketCloseStatus.MessageTooBig,
        RelayErrorCodes.Malformed or RelayErrorCodes.UnsupportedVersion or RelayErrorCodes.UnexpectedMessage => WebSocketCloseStatus.ProtocolError,
        _ => WebSocketCloseStatus.PolicyViolation,
    };
}
