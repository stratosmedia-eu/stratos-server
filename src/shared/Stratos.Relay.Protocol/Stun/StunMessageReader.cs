// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>
/// Parses one STUN datagram strictly (RFC 8489 §5, §14): the header's two leading zero bits, a length that matches the
/// datagram and is a multiple of 4, the magic cookie, attributes that fit with their padding, and a FINGERPRINT, when
/// present, that is the last attribute and matches. Anything else is not a STUN message.
/// </summary>
public static class StunMessageReader
{
    /// <summary>The most attributes one message may carry.</summary>
    public const int MaxAttributes = 32;

    /// <summary>Parses a datagram.</summary>
    /// <param name="datagram">The received bytes.</param>
    /// <param name="message">The message when acceptable; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the datagram is a well-formed STUN message.</returns>
    public static bool TryRead(ReadOnlySpan<byte> datagram, [NotNullWhen(true)] out StunMessage? message)
    {
        message = null;
        if (datagram.Length < Stun.HeaderBytes || datagram.Length > Stun.MaxDatagramBytes
            || (datagram[0] & 0xC0) != 0
            || BinaryPrimitives.ReadUInt16BigEndian(datagram[2..]) != datagram.Length - Stun.HeaderBytes
            || (datagram.Length & 3) != 0
            || BinaryPrimitives.ReadUInt32BigEndian(datagram[4..]) != Stun.MagicCookie)
        {
            return false;
        }

        var attributes = new List<StunField>();
        var hasFingerprint = false;
        var offset = Stun.HeaderBytes;
        while (offset < datagram.Length)
        {
            if (hasFingerprint || attributes.Count == MaxAttributes || datagram.Length - offset < 4)
            {
                // FINGERPRINT must be the last attribute (RFC 8489 §14.7).
                return false;
            }

            var type = BinaryPrimitives.ReadUInt16BigEndian(datagram[offset..]);
            var length = BinaryPrimitives.ReadUInt16BigEndian(datagram[(offset + 2)..]);
            var padded = (length + 3) & ~3;
            if (padded > datagram.Length - offset - 4)
            {
                return false;
            }

            var value = datagram.Slice(offset + 4, length);
            if (type == Stun.Fingerprint)
            {
                var expected = StunCrc32.Compute(datagram[..offset]) ^ Stun.FingerprintXor;
                if (length != 4 || BinaryPrimitives.ReadUInt32BigEndian(value) != expected)
                {
                    return false;
                }

                hasFingerprint = true;
            }

            attributes.Add(new(type, value.ToArray()));
            offset += 4 + padded;
        }

        message = new(
            BinaryPrimitives.ReadUInt16BigEndian(datagram),
            datagram.Slice(8, Stun.TransactionIdBytes).ToArray(),
            attributes,
            hasFingerprint);
        return true;
    }
}
