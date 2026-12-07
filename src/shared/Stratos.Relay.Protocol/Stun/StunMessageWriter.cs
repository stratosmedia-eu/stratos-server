// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>Writes the few STUN messages the relay and the peers send. None carries SOFTWARE or any other optional attribute.</summary>
public static class StunMessageWriter
{
    /// <summary>The length of a FINGERPRINT attribute with its header.</summary>
    public const int FingerprintBytes = 8;

    /// <summary>Writes a Binding request with a FINGERPRINT.</summary>
    /// <param name="transactionId">A fresh random 12-byte transaction ID.</param>
    /// <returns>The datagram.</returns>
    public static byte[] WriteBindingRequest(ReadOnlySpan<byte> transactionId)
    {
        var message = new byte[Stun.HeaderBytes + FingerprintBytes];
        WriteHeader(message, Stun.BindingRequest, transactionId);
        WriteFingerprint(message, Stun.HeaderBytes);
        return message;
    }

    /// <summary>Gets the length of a Binding success response.</summary>
    /// <param name="mapped">The mapped endpoint.</param>
    /// <param name="fingerprint">Whether the response carries a FINGERPRINT.</param>
    /// <returns>The length in bytes.</returns>
    public static int GetBindingSuccessLength(IPEndPoint mapped, bool fingerprint)
    {
        ArgumentNullException.ThrowIfNull(mapped);
        return Stun.HeaderBytes + 4 + StunAddress.GetValueLength(mapped.Address) + (fingerprint ? FingerprintBytes : 0);
    }

    /// <summary>Writes a Binding success response: XOR-MAPPED-ADDRESS, then FINGERPRINT when asked for.</summary>
    /// <param name="transactionId">The request's transaction ID.</param>
    /// <param name="mapped">The source endpoint the request came from.</param>
    /// <param name="fingerprint">Whether to add a FINGERPRINT (when the request had one).</param>
    /// <returns>The datagram.</returns>
    public static byte[] WriteBindingSuccess(ReadOnlySpan<byte> transactionId, IPEndPoint mapped, bool fingerprint)
    {
        var message = new byte[GetBindingSuccessLength(mapped, fingerprint)];
        WriteHeader(message, Stun.BindingSuccess, transactionId);
        var length = StunAddress.WriteXor(mapped, transactionId, message.AsSpan(Stun.HeaderBytes + 4));
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(Stun.HeaderBytes), Stun.XorMappedAddress);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(Stun.HeaderBytes + 2), (ushort)length);
        if (fingerprint)
        {
            WriteFingerprint(message, Stun.HeaderBytes + 4 + length);
        }

        return message;
    }

    /// <summary>
    /// Writes a Binding error response 420 (Unknown Attribute) with an empty reason phrase and the UNKNOWN-ATTRIBUTES list,
    /// then FINGERPRINT when asked for.
    /// </summary>
    /// <param name="transactionId">The request's transaction ID.</param>
    /// <param name="unknown">The comprehension-required attribute types the request carried and this code does not know.</param>
    /// <param name="fingerprint">Whether to add a FINGERPRINT (when the request had one).</param>
    /// <returns>The datagram.</returns>
    public static byte[] WriteUnknownAttributes(ReadOnlySpan<byte> transactionId, IReadOnlyList<ushort> unknown, bool fingerprint)
    {
        ArgumentNullException.ThrowIfNull(unknown);
        var listLength = unknown.Count * 2;
        var listPadded = (listLength + 3) & ~3;
        var message = new byte[Stun.HeaderBytes + 8 + 4 + listPadded + (fingerprint ? FingerprintBytes : 0)];
        WriteHeader(message, Stun.BindingError, transactionId);
        var span = message.AsSpan(Stun.HeaderBytes);
        BinaryPrimitives.WriteUInt16BigEndian(span, Stun.ErrorCode);
        BinaryPrimitives.WriteUInt16BigEndian(span[2..], 4);
        span[6] = 4;
        span[7] = 20;
        BinaryPrimitives.WriteUInt16BigEndian(span[8..], Stun.UnknownAttributes);
        BinaryPrimitives.WriteUInt16BigEndian(span[10..], (ushort)listLength);
        for (var i = 0; i < unknown.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(span[(12 + (2 * i))..], unknown[i]);
        }

        if (fingerprint)
        {
            WriteFingerprint(message, Stun.HeaderBytes + 12 + listPadded);
        }

        return message;
    }

    /// <summary>Writes the header; the length field covers everything after it, FINGERPRINT included.</summary>
    private static void WriteHeader(Span<byte> message, ushort type, ReadOnlySpan<byte> transactionId)
    {
        if (transactionId.Length != Stun.TransactionIdBytes)
        {
            throw new ArgumentException("A transaction ID is 12 bytes.", nameof(transactionId));
        }

        BinaryPrimitives.WriteUInt16BigEndian(message, type);
        BinaryPrimitives.WriteUInt16BigEndian(message[2..], (ushort)(message.Length - Stun.HeaderBytes));
        BinaryPrimitives.WriteUInt32BigEndian(message[4..], Stun.MagicCookie);
        transactionId.CopyTo(message[8..]);
    }

    /// <summary>Writes FINGERPRINT at the end: CRC-32 of everything before it, XORed with "STUN".</summary>
    private static void WriteFingerprint(Span<byte> message, int offset)
    {
        BinaryPrimitives.WriteUInt16BigEndian(message[offset..], Stun.Fingerprint);
        BinaryPrimitives.WriteUInt16BigEndian(message[(offset + 2)..], 4);
        BinaryPrimitives.WriteUInt32BigEndian(message[(offset + 4)..], StunCrc32.Compute(message[..offset]) ^ Stun.FingerprintXor);
    }
}
