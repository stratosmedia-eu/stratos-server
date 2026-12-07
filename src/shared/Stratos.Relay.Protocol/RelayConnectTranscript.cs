// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>
/// The exact bytes a client signs to ask a relay for a server (<see cref="ClientConnect"/>). Same layout as
/// <see cref="RelayRegistrationTranscript"/>, with its own domain label, so a client's connect signature can never pass as
/// a server registration or the other way round.
/// </summary>
/// <remarks>
/// Fields: <see cref="DomainLabel"/> (ASCII), relay ID (ASCII), nonce (32 bytes), the server ID the client asks for
/// (16 bytes, RFC 9562 byte order), the client's public key (32 bytes), timestamp (8 bytes, signed big-endian
/// milliseconds since the Unix epoch).
/// </remarks>
public static class RelayConnectTranscript
{
    /// <summary>The domain label that starts every connect transcript of this version.</summary>
    public const string DomainLabel = "stratos-relay-connect-v1";

    /// <summary>Builds the transcript.</summary>
    /// <param name="relayId">The relay ID (<see cref="RelayIds"/>).</param>
    /// <param name="nonce">The relay's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <param name="serverId">The server the client asks for.</param>
    /// <param name="clientKey">The client's Ed25519 public key, 32 bytes.</param>
    /// <param name="timestampMs">The client's timestamp in milliseconds since the Unix epoch.</param>
    /// <returns>The bytes to sign or verify.</returns>
    /// <exception cref="ArgumentException">Thrown when a field does not have its fixed form.</exception>
    public static byte[] Build(string relayId, ReadOnlySpan<byte> nonce, Guid serverId, ReadOnlySpan<byte> clientKey, long timestampMs) =>
        RelayTranscript.Build(DomainLabel, relayId, nonce, serverId, clientKey, timestampMs);
}
