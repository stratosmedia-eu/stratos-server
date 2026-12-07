// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// Reads one received tunnel message as the type the connection expects next, with the envelope checks of
/// <see cref="RelayMessageParser"/> first and the fields' exact forms after (tunnel IDs, keys, secrets, reasons).
/// </summary>
public static class TunnelMessageReader
{
    private static readonly RelayError Invalid = new(RelayErrorCodes.Malformed, "The message is not a valid relay message.");

    /// <summary>Reads a <see cref="ClientTunnel"/>. The field forms are checked with the signature (<see cref="RelayRegistrationChallenge.TryVerifyTunnel"/>).</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="request">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadClientTunnel(ReadOnlySpan<byte> message, [NotNullWhen(true)] out ClientTunnel? request, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.ClientTunnel, TunnelJsonContext.Default.ClientTunnel, out request, out error);

    /// <summary>Reads a <see cref="TunnelOpen"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="open">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadTunnelOpen(ReadOnlySpan<byte> message, [NotNullWhen(true)] out TunnelOpen? open, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.TunnelOpen, TunnelJsonContext.Default.TunnelOpen, out open, out error, static m =>
            TunnelIds.IsValid(m.Tunnel) && TunnelIds.IsValidJoinSecret(m.Join)
            && RelayEncoding.TryDecodeExact(m.ClientKey, RelayRegistrationTranscript.PublicKeyBytes, out _) ? null : Invalid);

    /// <summary>Reads a <see cref="TunnelRefuse"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="refuse">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadTunnelRefuse(ReadOnlySpan<byte> message, [NotNullWhen(true)] out TunnelRefuse? refuse, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.TunnelRefuse, TunnelJsonContext.Default.TunnelRefuse, out refuse, out error, static m => TunnelIds.IsValid(m.Tunnel) ? null : Invalid);

    /// <summary>Reads a <see cref="ServerJoin"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="join">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadServerJoin(ReadOnlySpan<byte> message, [NotNullWhen(true)] out ServerJoin? join, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.ServerJoin, TunnelJsonContext.Default.ServerJoin, out join, out error, static m =>
            TunnelIds.IsValid(m.Tunnel) && TunnelIds.IsValidJoinSecret(m.Join)
            && (m.Access is null || RelayEncoding.TryDecodeExact(m.Access, RelayProtocol.AccessProofBytes, out _)) ? null : Invalid);

    /// <summary>Reads a <see cref="TunnelReady"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="ready">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadTunnelReady(ReadOnlySpan<byte> message, [NotNullWhen(true)] out TunnelReady? ready, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.TunnelReady, TunnelJsonContext.Default.TunnelReady, out ready, out error, static m => TunnelIds.IsValid(m.Tunnel) ? null : Invalid);

    /// <summary>Reads a <see cref="TunnelClose"/>.</summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="close">The message when acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryReadTunnelClose(ReadOnlySpan<byte> message, [NotNullWhen(true)] out TunnelClose? close, [NotNullWhen(false)] out RelayError? error) =>
        RelayMessageReader.TryRead(message, TunnelMessageTypes.TunnelClose, TunnelJsonContext.Default.TunnelClose, out close, out error, static m =>
            TunnelIds.IsValid(m.Tunnel) && TunnelCloseReasons.IsKnown(m.Reason) ? null : Invalid);
}
