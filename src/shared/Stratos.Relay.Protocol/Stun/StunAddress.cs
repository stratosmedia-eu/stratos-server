// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>The value of (XOR-)MAPPED-ADDRESS: a reserved byte, the family, the port and the address (RFC 8489 §14.1, §14.2).</summary>
public static class StunAddress
{
    /// <summary>Family byte of IPv4.</summary>
    public const byte FamilyIPv4 = 0x01;

    /// <summary>Family byte of IPv6.</summary>
    public const byte FamilyIPv6 = 0x02;

    /// <summary>Gets the length of an encoded value for an address.</summary>
    /// <param name="address">The address; an IPv4-mapped IPv6 address counts as IPv4.</param>
    /// <returns>8 for IPv4, 20 for IPv6.</returns>
    public static int GetValueLength(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Normalize(address).AddressFamily == AddressFamily.InterNetwork ? 8 : 20;
    }

    /// <summary>Writes an XOR-MAPPED-ADDRESS value.</summary>
    /// <param name="endPoint">The endpoint; an IPv4-mapped IPv6 address is written as IPv4.</param>
    /// <param name="transactionId">The 12-byte transaction ID of the message.</param>
    /// <param name="destination">Where to write; at least <see cref="GetValueLength"/> bytes.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteXor(IPEndPoint endPoint, ReadOnlySpan<byte> transactionId, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(endPoint);
        var address = Normalize(endPoint.Address);
        var length = GetValueLength(address);
        destination[0] = 0;
        destination[1] = address.AddressFamily == AddressFamily.InterNetwork ? FamilyIPv4 : FamilyIPv6;
        BinaryPrimitives.WriteUInt16BigEndian(destination[2..], (ushort)(endPoint.Port ^ (Stun.MagicCookie >> 16)));
        address.TryWriteBytes(destination[4..length], out _);
        XorAddress(destination[4..length], transactionId);
        return length;
    }

    /// <summary>Decodes a MAPPED-ADDRESS or XOR-MAPPED-ADDRESS value.</summary>
    /// <param name="value">The attribute value.</param>
    /// <param name="transactionId">The 12-byte transaction ID of the message.</param>
    /// <param name="xor">Whether the value is the XORed form.</param>
    /// <param name="endPoint">The endpoint when the value is well formed; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the value is well formed.</returns>
    public static bool TryDecode(ReadOnlySpan<byte> value, ReadOnlySpan<byte> transactionId, bool xor, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPEndPoint? endPoint)
    {
        endPoint = null;
        var addressLength = value.Length switch
        {
            8 when value[1] == FamilyIPv4 => 4,
            20 when value[1] == FamilyIPv6 => 16,
            _ => 0,
        };
        if (addressLength == 0 || transactionId.Length != Stun.TransactionIdBytes)
        {
            return false;
        }

        var port = BinaryPrimitives.ReadUInt16BigEndian(value[2..]);
        Span<byte> address = stackalloc byte[addressLength];
        value.Slice(4, addressLength).CopyTo(address);
        if (xor)
        {
            port ^= (ushort)(Stun.MagicCookie >> 16);
            XorAddress(address, transactionId);
        }

        endPoint = new(new IPAddress(address), port);
        return true;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>XORs the address bytes with the magic cookie, then (IPv6) the transaction ID.</summary>
    private static void XorAddress(Span<byte> address, ReadOnlySpan<byte> transactionId)
    {
        Span<byte> mask = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(mask, Stun.MagicCookie);
        transactionId.CopyTo(mask[4..]);
        for (var i = 0; i < address.Length; i++)
        {
            address[i] ^= mask[i];
        }
    }
}
