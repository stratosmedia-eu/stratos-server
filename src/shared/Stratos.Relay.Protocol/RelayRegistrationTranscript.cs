// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>
/// The exact bytes a server signs to register with a relay. Every field is written as a 4-byte big-endian length followed
/// by its bytes, in a fixed order after the domain label, so no two different registrations share a transcript and no other
/// signed format of the server (a JWT signing input, an audit checkpoint) can be mistaken for one.
/// </summary>
/// <remarks>
/// Fields: <see cref="DomainLabel"/> (ASCII), relay ID (ASCII), nonce (32 bytes), server ID (16 bytes, RFC 9562 byte
/// order), public key (32 bytes), timestamp (8 bytes, signed big-endian milliseconds since the Unix epoch).
/// </remarks>
public static class RelayRegistrationTranscript
{
    /// <summary>The domain label that starts every registration transcript of this version.</summary>
    public const string DomainLabel = "stratos-relay-register-v1";

    /// <summary>The length of an Ed25519 public key in bytes.</summary>
    public const int PublicKeyBytes = 32;

    /// <summary>Builds the transcript.</summary>
    /// <param name="relayId">The relay ID (<see cref="RelayIds"/>).</param>
    /// <param name="nonce">The relay's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="publicKey">The server's Ed25519 public key, <see cref="PublicKeyBytes"/> long.</param>
    /// <param name="timestampMs">The server's timestamp in milliseconds since the Unix epoch.</param>
    /// <returns>The bytes to sign or verify.</returns>
    /// <exception cref="ArgumentException">Thrown when a field does not have its fixed form.</exception>
    public static byte[] Build(string relayId, ReadOnlySpan<byte> nonce, Guid serverId, ReadOnlySpan<byte> publicKey, long timestampMs) =>
        RelayTranscript.Build(DomainLabel, relayId, nonce, serverId, publicKey, timestampMs);
}
