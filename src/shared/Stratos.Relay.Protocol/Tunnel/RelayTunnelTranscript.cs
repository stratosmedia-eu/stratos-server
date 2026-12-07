// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// The exact bytes a device signs to ask a relay for a tunnel (<see cref="ClientTunnel"/>). Same layout as
/// <see cref="RelayConnectTranscript"/>, with its own domain label, so a tunnel request can never pass as a connect request
/// or a registration, or the other way round (<c>TUNNEL.md</c> section 3.2).
/// </summary>
public static class RelayTunnelTranscript
{
    /// <summary>The domain label that starts every tunnel transcript of this version.</summary>
    public const string DomainLabel = "stratos-relay-tunnel-v1";

    /// <summary>Builds the transcript.</summary>
    /// <param name="relayId">The relay ID (<see cref="RelayIds"/>).</param>
    /// <param name="nonce">The relay's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <param name="serverId">The server the device asks for.</param>
    /// <param name="clientKey">The device's Ed25519 public key, 32 bytes.</param>
    /// <param name="timestampMs">The device's timestamp in milliseconds since the Unix epoch.</param>
    /// <returns>The bytes to sign or verify.</returns>
    /// <exception cref="ArgumentException">Thrown when a field does not have its fixed form.</exception>
    public static byte[] Build(string relayId, ReadOnlySpan<byte> nonce, Guid serverId, ReadOnlySpan<byte> clientKey, long timestampMs) =>
        RelayTranscript.Build(DomainLabel, relayId, nonce, serverId, clientKey, timestampMs);
}
