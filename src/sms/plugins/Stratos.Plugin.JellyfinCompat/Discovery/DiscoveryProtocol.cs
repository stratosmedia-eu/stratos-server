// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Discovery;

/// <summary>
/// Jellyfin's LAN discovery, as its clients speak it: a client broadcasts a question on UDP port 7359, and a
/// server answers the sender with a small JSON document that names its address.
/// </summary>
internal static class DiscoveryProtocol
{
    /// <summary>The question a Jellyfin client broadcasts.</summary>
    public const string Question = "who is JellyfinServer?";

    /// <summary>The longest datagram that is looked at; a real question is 22 bytes.</summary>
    public const int MaxQuestionLength = 256;

    /// <summary>Tells whether a datagram is the discovery question.</summary>
    /// <param name="datagram">The received bytes.</param>
    /// <returns><c>true</c> when the datagram contains <see cref="Question"/>, in any letter case.</returns>
    public static bool IsQuestion(ReadOnlySpan<byte> datagram) =>
        datagram.Length is > 0 and <= MaxQuestionLength
        && Encoding.UTF8.GetString(datagram).Contains(Question, StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds the answer.</summary>
    /// <param name="address">The address clients should use to reach the compat API.</param>
    /// <param name="serverId">The identifier of the server.</param>
    /// <param name="serverName">The name of the server.</param>
    /// <returns>The datagram to send back.</returns>
    public static byte[] CreateAnswer(string address, Guid serverId, string serverName) =>
        JsonSerializer.SerializeToUtf8Bytes(new ServerDiscoveryInfo(address, serverId.ToString("N"), serverName), CompatJson.Options);

    /// <summary>
    /// Tells whether an address belongs to a local network. Only those are answered, so the port cannot be
    /// used from the internet to send unrequested datagrams to somebody else (the sender address of UDP can be forged).
    /// </summary>
    /// <param name="address">The sender of a question.</param>
    /// <returns>
    /// <c>true</c> for loopback, private (10/8, 172.16/12, 192.168/16), link-local (169.254/16) and shared (100.64/10:
    /// carrier-grade NAT, Tailscale) IPv4 addresses, and for IPv6 loopback, link-local (fe80::/10) and unique-local
    /// (fc00::/7) addresses.
    /// </returns>
    public static bool IsLocalNetwork(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // IsIPv6LinkLocal covers fe80::/10; unique-local addresses start with fc or fd (RFC 4193).
            Span<byte> v6 = stackalloc byte[16];
            address.TryWriteBytes(v6, out _);
            return address.Equals(IPAddress.IPv6Loopback) || address.IsIPv6LinkLocal || (v6[0] & 0xFE) == 0xFC;
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        return bytes[0] switch
        {
            10 or 127 => true,
            172 => bytes[1] is >= 16 and <= 31,
            192 => bytes[1] == 168,
            169 => bytes[1] == 254,

            // 100.64.0.0/10: the second byte runs from 64 to 127.
            100 => bytes[1] is >= 64 and <= 127,
            _ => false,
        };
    }
}
