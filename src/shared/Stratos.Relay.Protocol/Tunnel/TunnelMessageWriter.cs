// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Writes a tunnel message as the UTF-8 JSON of one WebSocket text frame.</summary>
public static class TunnelMessageWriter
{
    /// <summary>Writes a <see cref="ClientTunnel"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(ClientTunnel message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.ClientTunnel);

    /// <summary>Writes a <see cref="TunnelOpen"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(TunnelOpen message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.TunnelOpen);

    /// <summary>Writes a <see cref="TunnelRefuse"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(TunnelRefuse message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.TunnelRefuse);

    /// <summary>Writes a <see cref="ServerJoin"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(ServerJoin message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.ServerJoin);

    /// <summary>Writes a <see cref="TunnelReady"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(TunnelReady message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.TunnelReady);

    /// <summary>Writes a <see cref="TunnelClose"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(TunnelClose message) => RelayMessageWriter.Write(message, TunnelJsonContext.Default.TunnelClose);
}
