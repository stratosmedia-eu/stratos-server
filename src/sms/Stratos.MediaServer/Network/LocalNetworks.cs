// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.MediaServer.Network;

/// <summary>Tells addresses of the home network (and of the machine itself) from addresses on the internet.</summary>
internal static class LocalNetworks
{
    private static readonly IPNetwork[] _networks =
    [
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("169.254.0.0/16"),

        // Shared address space (RFC 6598): carrier-grade NAT, and the addresses Tailscale hands out.
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("::1/128"),
        IPNetwork.Parse("fe80::/10"),

        // Unique local addresses (RFC 4193), the IPv6 counterpart of the private ranges.
        IPNetwork.Parse("fc00::/7"),
    ];

    /// <summary>Tells whether an address belongs to a private, link-local, shared (CGNAT) or loopback range.</summary>
    /// <param name="address">The address; an IPv4 address mapped to IPv6 counts as the IPv4 address.</param>
    /// <returns><c>true</c> for an address of the home network or of this machine.</returns>
    public static bool Contains(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var normal = Normalize(address);
        return Array.Exists(_networks, network => network.Contains(normal));
    }

    /// <summary>Returns the IPv4 address behind an IPv4-mapped IPv6 address, and any other address unchanged.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The address in the form the range checks use.</returns>
    public static IPAddress Normalize(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }
}
