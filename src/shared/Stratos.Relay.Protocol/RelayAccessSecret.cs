// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The shared secret of a private relay (SMRS-04, PROTOCOL.md section 12): an owner runs a relay for their own server and
/// devices only, and every peer proves it knows the secret before the relay does any other work for it. The secret itself
/// never goes over the wire: the peer sends an HMAC over the relay ID and the connection's nonce, which the relay compares
/// in constant time. <see cref="ToString"/> prints nothing of the secret, so a log line or a record that holds it cannot
/// leak it.
/// </summary>
public sealed class RelayAccessSecret
{
    /// <summary>The domain label at the start of the authenticated input.</summary>
    public const string DomainLabel = "stratos-relay-access-v1";

    private readonly byte[] _secret;

    /// <summary>Creates the secret from the text the operator configured.</summary>
    /// <param name="secret">The secret, at least <see cref="RelayProtocol.MinAccessSecretBytes"/> bytes in UTF-8.</param>
    /// <exception cref="ArgumentException">Thrown when the secret is shorter; the message never contains it.</exception>
    public RelayAccessSecret(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        _secret = Encoding.UTF8.GetBytes(secret);
        if (_secret.Length < RelayProtocol.MinAccessSecretBytes)
        {
            CryptographicOperations.ZeroMemory(_secret);
            throw new ArgumentException($"The relay's access secret must have at least {RelayProtocol.MinAccessSecretBytes} bytes.", nameof(secret));
        }
    }

    /// <summary>Computes the proof a peer sends in its answer to the hello.</summary>
    /// <param name="relayId">The relay ID the peer connected to.</param>
    /// <param name="nonce">The connection's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <returns>The proof, <see cref="RelayProtocol.AccessProofBytes"/> long.</returns>
    /// <exception cref="ArgumentException">Thrown when the relay ID or the nonce is outside its form.</exception>
    public byte[] ComputeProof(string relayId, ReadOnlySpan<byte> nonce)
    {
        if (!RelayIds.IsValid(relayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(relayId));
        }

        if (nonce.Length != RelayProtocol.NonceBytes)
        {
            throw new ArgumentException("The nonce has the wrong length.", nameof(nonce));
        }

        ReadOnlySpan<byte> label = Encoding.ASCII.GetBytes(DomainLabel);
        ReadOnlySpan<byte> relay = Encoding.ASCII.GetBytes(relayId);
        var input = new byte[(3 * sizeof(int)) + label.Length + relay.Length + nonce.Length];
        var position = 0;
        Append(input, ref position, label);
        Append(input, ref position, relay);
        Append(input, ref position, nonce);
        return HMACSHA256.HashData(_secret, input);
    }

    /// <summary>Checks a peer's proof in constant time.</summary>
    /// <param name="relayId">The relay's own ID.</param>
    /// <param name="nonce">The connection's own nonce.</param>
    /// <param name="proof">The peer's proof; <c>null</c> when it sent none.</param>
    /// <returns><c>true</c> when the proof matches.</returns>
    public bool Verify(string relayId, ReadOnlySpan<byte> nonce, byte[]? proof)
    {
        var expected = ComputeProof(relayId, nonce);
        return proof is not null && CryptographicOperations.FixedTimeEquals(expected, proof);
    }

    /// <summary>Prints the type name only, never the secret.</summary>
    /// <returns>A fixed text.</returns>
    public override string ToString() => nameof(RelayAccessSecret);

    private static void Append(Span<byte> input, ref int position, ReadOnlySpan<byte> field)
    {
        BinaryPrimitives.WriteUInt32BigEndian(input[position..], (uint)field.Length);
        position += sizeof(int);
        field.CopyTo(input[position..]);
        position += field.Length;
    }
}
