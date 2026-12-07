// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.Core.Net;

/// <summary>
/// The IPv6 discard prefix <c>100::/64</c> (RFC 6666). The server gives a tunnelled connection (a device that came through a
/// relay) an address from it: never a real caller's, so it is never local, and one address stands for one device key.
/// </summary>
public static class DiscardPrefix
{
    /// <summary>Gets whether an address is in <c>100::/64</c>.</summary>
    /// <param name="address">The address; <c>null</c> and IPv4 addresses are not.</param>
    /// <returns><c>true</c> for an address of a tunnelled device.</returns>
    public static bool Contains(IPAddress? address)
    {
        if (address is null || address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[16];
        return address.TryWriteBytes(bytes, out _) && bytes[0] == 0x01 && !bytes[1..8].ContainsAnyExcept((byte)0);
    }
}
