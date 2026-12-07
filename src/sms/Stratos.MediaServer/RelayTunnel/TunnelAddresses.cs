// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Net;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// The addresses a tunnelled connection shows the HTTP stack (<c>TUNNEL.md</c> section 7): from the discard prefix
/// <c>100::/64</c> (RFC 6666), so they are never local, never loopback, never a trusted proxy, and never a real address.
/// The remote address's low 64 bits come from the device key, so per-address rate limits count per device.
/// </summary>
internal static class TunnelAddresses
{
    /// <summary>The TLS server name a device sends for the Jellyfin-compatible API.</summary>
    public const string JellyfinServerName = "jellyfin.tunnel.stratos.invalid";

    /// <summary>The TLS server name a device sends for the Stratos API (any other name means the same).</summary>
    public const string MediaServerName = "tunnel.stratos.invalid";

    /// <summary>Gets the local address of every tunnelled connection: <c>100::</c>.</summary>
    public static IPAddress Local { get; } = IPAddress.Parse("100::");

    /// <summary>Gets the remote address that stands for a device: <c>100::</c> plus the first 8 bytes of SHA-256 of its key.</summary>
    /// <param name="deviceKey">The device's public key, unpadded base64url.</param>
    /// <returns>An address in <c>100::/64</c>.</returns>
    public static IPAddress ForDevice(string deviceKey)
    {
        Span<byte> address = stackalloc byte[16];
        address[0] = 0x01;
        SHA256.HashData(Encoding.ASCII.GetBytes(deviceKey)).AsSpan(0, 8).CopyTo(address[8..]);
        return new IPAddress(address);
    }

    /// <summary>Gets whether an address is one of the tunnel's (in <c>100::/64</c>).</summary>
    /// <param name="address">The address.</param>
    /// <returns><c>true</c> for a tunnel address.</returns>
    public static bool IsTunnel(IPAddress? address) => DiscardPrefix.Contains(address);
}
