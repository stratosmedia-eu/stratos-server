// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.Core.Net;

/// <summary>
/// Decides which addresses the server may connect to when it fetches something on its own
/// (metadata providers, feeds, webhooks): the defence against server-side request forgery.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Public"/> allows globally routable addresses only. <see cref="PrivateNetworksAllowed"/>
/// also allows the private ranges (RFC 1918 and IPv6 ULA <c>fc00::/7</c>), for an admin who points a
/// provider at a machine on the home network. Both always refuse: this host (<c>0.0.0.0/8</c>, <c>::</c>),
/// loopback, link-local (the cloud metadata address <c>169.254.169.254</c> is in it), multicast,
/// broadcast and the reserved block <c>240.0.0.0/4</c>, carrier-grade NAT <c>100.64.0.0/10</c> (Tailscale
/// lives there), <c>192.0.0.0/24</c>, <c>192.88.99.0/24</c>, the documentation ranges, and
/// <c>198.18.0.0/15</c>.
/// </para>
/// <para>
/// An IPv6 address that carries an IPv4 address (IPv4-mapped <c>::ffff:a.b.c.d</c>, NAT64
/// <c>64:ff9b::/96</c>, 6to4 <c>2002::/16</c>) is judged by the IPv4 address inside it, so none of them
/// is a way around the IPv4 rules. Every other IPv6 address must be in global unicast <c>2000::/3</c>
/// and outside the documentation, benchmarking, Teredo, and ORCHID blocks.
/// </para>
/// <para>Immutable and thread-safe.</para>
/// </remarks>
public sealed class OutboundAddressPolicy
{
    private readonly bool _privateNetworksAllowed;

    private OutboundAddressPolicy(bool privateNetworksAllowed) => _privateNetworksAllowed = privateNetworksAllowed;

    /// <summary>Gets the default policy: globally routable addresses only.</summary>
    public static OutboundAddressPolicy Public { get; } = new(privateNetworksAllowed: false);

    /// <summary>Gets the policy that also allows RFC 1918 and IPv6 ULA addresses. Loopback stays refused.</summary>
    public static OutboundAddressPolicy PrivateNetworksAllowed { get; } = new(privateNetworksAllowed: true);

    /// <summary>Tells whether the server may connect to an address.</summary>
    /// <param name="address">The address the host name resolved to, or the literal address of a URL.</param>
    /// <returns><c>true</c> when the policy allows the address.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="address"/> is <c>null</c>.</exception>
    public bool IsAllowed(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return IsIPv4Allowed(address.GetAddressBytes());
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[16];
        return address.TryWriteBytes(bytes, out _) && IsIPv6Allowed(bytes);
    }

    private static readonly byte[] _ec2MetadataV6 = IPAddress.Parse("fd00:ec2::254").GetAddressBytes();

    private bool IsIPv4Allowed(ReadOnlySpan<byte> b)
    {
        // A fixed list of the ranges that are never allowed; the order follows the address space.
        var never = b[0] == 0                                           // 0.0.0.0/8
            || (b[0] == 100 && (b[1] & 0xC0) == 64)                     // 100.64.0.0/10
            || b[0] == 127                                              // 127.0.0.0/8
            || (b[0] == 169 && b[1] == 254)                             // 169.254.0.0/16
            || (b[0] == 192 && b[1] == 0 && b[2] == 0)                  // 192.0.0.0/24
            || (b[0] == 192 && b[1] == 0 && b[2] == 2)                  // 192.0.2.0/24
            || (b[0] == 192 && b[1] == 88 && b[2] == 99)                // 192.88.99.0/24
            || (b[0] == 198 && (b[1] & 0xFE) == 18)                     // 198.18.0.0/15
            || (b[0] == 198 && b[1] == 51 && b[2] == 100)               // 198.51.100.0/24
            || (b[0] == 203 && b[1] == 0 && b[2] == 113)                // 203.0.113.0/24
            || b[0] >= 224;                                             // multicast, reserved, broadcast
        if (never)
        {
            return false;
        }

        var isPrivate = b[0] == 10
            || (b[0] == 172 && (b[1] & 0xF0) == 16)
            || (b[0] == 192 && b[1] == 168);
        return !isPrivate || _privateNetworksAllowed;
    }

    private bool IsIPv6Allowed(ReadOnlySpan<byte> b)
    {
        // ::ffff:a.b.c.d (IPv4-mapped).
        if (b[..10].IndexOfAnyExcept((byte)0) < 0 && b[10] == 0xFF && b[11] == 0xFF)
        {
            return IsIPv4Allowed(b[12..]);
        }

        // 64:ff9b::/96 (NAT64): the IPv4 address is the last 32 bits.
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B && b[4..12].IndexOfAnyExcept((byte)0) < 0)
        {
            return IsIPv4Allowed(b[12..]);
        }

        // 2002::/16 (6to4): the IPv4 address follows the prefix.
        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return IsIPv4Allowed(b[2..6]);
        }

        // Unique local addresses, fc00::/7, except the cloud metadata service that lives in that range
        // (fd00:ec2::254, the IPv6 twin of 169.254.169.254): it hands out the host's credentials.
        if ((b[0] & 0xFE) == 0xFC)
        {
            return _privateNetworksAllowed && !b.SequenceEqual(_ec2MetadataV6);
        }

        // Anything outside global unicast 2000::/3 is loopback, unspecified, link-local, site-local,
        // multicast, local-use NAT64 (64:ff9b:1::/48), or reserved.
        if ((b[0] & 0xE0) != 0x20)
        {
            return false;
        }

        var never = (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00)          // 2001::/32 Teredo
            || (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x02 && b[4] == 0x00 && b[5] == 0x00) // 2001:2::/48 benchmarking
            || (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && (b[3] & 0xF0) == 0x10)       // 2001:10::/28 ORCHID
            || (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8)                // 2001:db8::/32 documentation
            || (b[0] == 0x3F && b[1] == 0xFF && (b[2] & 0xF0) == 0x00);                      // 3fff::/20 documentation
        return !never;
    }
}
