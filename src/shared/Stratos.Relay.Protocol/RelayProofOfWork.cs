// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The proof of work a relay may ask for before it verifies a signature (SMRS-04, PROTOCOL.md section 12): the peer finds
/// <see cref="RelayProtocol.PowNonceBytes"/> bytes for which SHA-256 over the relay ID, the connection's nonce and those
/// bytes starts with the asked number of zero bits. Checking costs the relay one hash; finding costs the peer about
/// 2^bits hashes, so a flood of handshakes costs its sender more than the relay.
/// </summary>
/// <remarks>
/// The input is <c>len(label) label len(relayId) relayId len(nonce) nonce answer</c> with 4-byte big-endian lengths and the
/// label <see cref="DomainLabel"/>. The relay ID binds the work to one relay: work a hostile relay obtains from a server for
/// another relay's nonce is worthless there, because that relay checks with its own ID.
/// </remarks>
public static class RelayProofOfWork
{
    /// <summary>The domain label at the start of the hashed input.</summary>
    public const string DomainLabel = "stratos-relay-pow-v1";

    /// <summary>Finds an answer for a relay's challenge.</summary>
    /// <param name="relayId">The relay ID (<see cref="RelayIds"/>).</param>
    /// <param name="nonce">The connection's nonce, <see cref="RelayProtocol.NonceBytes"/> long.</param>
    /// <param name="bits">The difficulty, 0 to <see cref="RelayProtocol.MaxPowBits"/>.</param>
    /// <param name="cancellationToken">Token to cancel the search.</param>
    /// <returns>The answer, <see cref="RelayProtocol.PowNonceBytes"/> long.</returns>
    /// <exception cref="ArgumentException">Thrown when a field is outside its form.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static byte[] Solve(string relayId, ReadOnlySpan<byte> nonce, int bits, CancellationToken cancellationToken = default)
    {
        var input = BuildInput(relayId, nonce, bits);
        var answer = input.AsSpan(input.Length - RelayProtocol.PowNonceBytes);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        for (ulong counter = 0; ; counter++)
        {
            if ((counter & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            BinaryPrimitives.WriteUInt64BigEndian(answer, counter);
            SHA256.HashData(input, hash);
            if (HasLeadingZeroBits(hash, bits))
            {
                return answer.ToArray();
            }
        }
    }

    /// <summary>Checks an answer: one hash.</summary>
    /// <param name="relayId">The relay's own ID.</param>
    /// <param name="nonce">The connection's own nonce.</param>
    /// <param name="bits">The difficulty the relay asked for on this connection.</param>
    /// <param name="answer">The peer's answer.</param>
    /// <returns><c>true</c> when the answer has the right length and meets the difficulty.</returns>
    /// <exception cref="ArgumentException">Thrown when the relay ID, the nonce or the difficulty is outside its form.</exception>
    public static bool Verify(string relayId, ReadOnlySpan<byte> nonce, int bits, ReadOnlySpan<byte> answer)
    {
        var input = BuildInput(relayId, nonce, bits);
        if (answer.Length != RelayProtocol.PowNonceBytes)
        {
            return false;
        }

        answer.CopyTo(input.AsSpan(input.Length - RelayProtocol.PowNonceBytes));
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);
        return HasLeadingZeroBits(hash, bits);
    }

    /// <summary>Whether a hash starts with at least <paramref name="bits"/> zero bits.</summary>
    /// <param name="hash">The hash.</param>
    /// <param name="bits">The number of bits.</param>
    /// <returns><c>true</c> when it does.</returns>
    internal static bool HasLeadingZeroBits(ReadOnlySpan<byte> hash, int bits)
    {
        var whole = bits / 8;
        for (var i = 0; i < whole; i++)
        {
            if (hash[i] != 0)
            {
                return false;
            }
        }

        var rest = bits % 8;
        return rest == 0 || (hash[whole] >> (8 - rest)) == 0;
    }

    private static byte[] BuildInput(string relayId, ReadOnlySpan<byte> nonce, int bits)
    {
        if (!RelayIds.IsValid(relayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(relayId));
        }

        if (nonce.Length != RelayProtocol.NonceBytes)
        {
            throw new ArgumentException("The nonce has the wrong length.", nameof(nonce));
        }

        if (bits is < 0 or > RelayProtocol.MaxPowBits)
        {
            throw new ArgumentException("The difficulty is outside the protocol's range.", nameof(bits));
        }

        ReadOnlySpan<byte> label = Encoding.ASCII.GetBytes(DomainLabel);
        ReadOnlySpan<byte> relay = Encoding.ASCII.GetBytes(relayId);
        var input = new byte[(3 * sizeof(int)) + label.Length + relay.Length + nonce.Length + RelayProtocol.PowNonceBytes];
        var position = 0;
        Append(input, ref position, label);
        Append(input, ref position, relay);
        Append(input, ref position, nonce);
        return input;
    }

    private static void Append(Span<byte> input, ref int position, ReadOnlySpan<byte> field)
    {
        BinaryPrimitives.WriteUInt32BigEndian(input[position..], (uint)field.Length);
        position += sizeof(int);
        field.CopyTo(input[position..]);
        position += field.Length;
    }
}
