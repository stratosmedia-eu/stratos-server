// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Stratos.Relay.Protocol;

/// <summary>Writes a message as the UTF-8 JSON of one WebSocket text frame.</summary>
public static class RelayMessageWriter
{
    /// <summary>Writes a <see cref="RelayHello"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(RelayHello message) => Write(message, RelayJsonContext.Default.RelayHello);

    /// <summary>Writes a <see cref="ServerRegister"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(ServerRegister message) => Write(message, RelayJsonContext.Default.ServerRegister);

    /// <summary>Writes a <see cref="RelayWelcome"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(RelayWelcome message) => Write(message, RelayJsonContext.Default.RelayWelcome);

    /// <summary>Writes a <see cref="ServerClients"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(ServerClients message) => Write(message, RelayJsonContext.Default.ServerClients);

    /// <summary>Writes a <see cref="RelayErrorMessage"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(RelayErrorMessage message) => Write(message, RelayJsonContext.Default.RelayErrorMessage);

    /// <summary>Writes a <see cref="ClientConnect"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(ClientConnect message) => Write(message, RelayJsonContext.Default.ClientConnect);

    /// <summary>Writes a <see cref="RelayConnected"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(RelayConnected message) => Write(message, RelayJsonContext.Default.RelayConnected);

    /// <summary>Writes a <see cref="SessionOpen"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(SessionOpen message) => Write(message, RelayJsonContext.Default.SessionOpen);

    /// <summary>Writes a <see cref="SignalOffer"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(SignalOffer message) => Write(message, RelayJsonContext.Default.SignalOffer);

    /// <summary>Writes a <see cref="SignalAnswer"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(SignalAnswer message) => Write(message, RelayJsonContext.Default.SignalAnswer);

    /// <summary>Writes a <see cref="SignalCandidates"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(SignalCandidates message) => Write(message, RelayJsonContext.Default.SignalCandidates);

    /// <summary>Writes a <see cref="PunchStart"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(PunchStart message) => Write(message, RelayJsonContext.Default.PunchStart);

    /// <summary>Writes a <see cref="SessionClose"/>.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Write(SessionClose message) => Write(message, RelayJsonContext.Default.SessionClose);

    internal static byte[] Write<T>(T message, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(message);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, typeInfo);
        if (bytes.Length > RelayProtocol.MaxMessageBytes)
        {
            // A bug of the sender (too many keys in one message), never something a peer could cause.
            throw new InvalidOperationException("The message is larger than the protocol allows.");
        }

        return bytes;
    }
}
