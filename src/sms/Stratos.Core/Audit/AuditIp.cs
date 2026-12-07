// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.Core.Audit;

/// <summary>Truncates source addresses for the trail (AUDIT-R1 §4.2): IPv4 to /24, IPv6 to /48.</summary>
public static class AuditIp
{
    /// <summary>Truncates an address.</summary>
    /// <param name="address">The address as text.</param>
    /// <returns>The truncated address (<c>192.0.2.0</c>, <c>2001:db8:1::</c>), or <c>null</c> when the text is not an address.</returns>
    public static string? Truncate(string? address)
    {
        if (!IPAddress.TryParse(address, out var ip))
        {
            return null;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        var bytes = ip.GetAddressBytes();
        var keep = ip.AddressFamily == AddressFamily.InterNetwork ? 3 : 6;
        Array.Clear(bytes, keep, bytes.Length - keep);
        return new IPAddress(bytes).ToString();
    }
}
