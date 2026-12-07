// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The shared layout of the signed transcripts (<see cref="RelayRegistrationTranscript"/>, <see cref="RelayConnectTranscript"/>):
/// six length-prefixed fields after a domain label that tells the uses apart.
/// </summary>
internal static class RelayTranscript
{
    /// <summary>Builds a transcript.</summary>
    /// <param name="label">The domain label of the use (ASCII).</param>
    /// <param name="relayId">The relay ID (<see cref="RelayIds"/>).</param>
    /// <param name="nonce">The relay's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="publicKey">The signer's Ed25519 public key, 32 bytes.</param>
    /// <param name="timestampMs">The signer's timestamp in milliseconds since the Unix epoch.</param>
    /// <returns>The bytes to sign or verify.</returns>
    /// <exception cref="ArgumentException">Thrown when a field does not have its fixed form.</exception>
    public static byte[] Build(string label, string relayId, ReadOnlySpan<byte> nonce, Guid serverId, ReadOnlySpan<byte> publicKey, long timestampMs)
    {
        if (!RelayIds.IsValid(relayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(relayId));
        }

        if (nonce.Length != RelayProtocol.NonceBytes)
        {
            throw new ArgumentException("The nonce has the wrong length.", nameof(nonce));
        }

        if (publicKey.Length != RelayRegistrationTranscript.PublicKeyBytes)
        {
            throw new ArgumentException("The public key has the wrong length.", nameof(publicKey));
        }

        Span<byte> timestamp = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(timestamp, timestampMs);
        ReadOnlySpan<byte> domain = Encoding.ASCII.GetBytes(label);
        ReadOnlySpan<byte> relay = Encoding.ASCII.GetBytes(relayId);
        ReadOnlySpan<byte> server = serverId.ToByteArray(bigEndian: true);

        var transcript = new byte[(6 * sizeof(int)) + domain.Length + relay.Length + nonce.Length + server.Length + publicKey.Length + timestamp.Length];
        var position = 0;
        Append(transcript, ref position, domain);
        Append(transcript, ref position, relay);
        Append(transcript, ref position, nonce);
        Append(transcript, ref position, server);
        Append(transcript, ref position, publicKey);
        Append(transcript, ref position, timestamp);
        return transcript;
    }

    private static void Append(Span<byte> transcript, ref int position, ReadOnlySpan<byte> field)
    {
        BinaryPrimitives.WriteUInt32BigEndian(transcript[position..], (uint)field.Length);
        position += sizeof(int);
        field.CopyTo(transcript[position..]);
        position += field.Length;
    }
}
