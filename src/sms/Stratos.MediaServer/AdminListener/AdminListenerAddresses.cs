// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.AdminListener;

/// <summary>The addresses the administration listens on (DECISIONS.md D-37): home-network addresses only, never every interface.</summary>
internal static class AdminListenerAddresses
{
    // The VPNs that hand out addresses from shared ranges: carrier-grade NAT (RFC 6598, Tailscale's IPv4) and Tailscale's
    // IPv6 prefix. Both count as the home network for media but not for the administration (D-37 note, owner, 2026-10-23).
    private static readonly IPNetwork[] CgnatVpn = [IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("fd7a:115c:a1e0::/48")];

    /// <summary>Builds the listening URLs of the administration.</summary>
    /// <param name="port">The administration port.</param>
    /// <param name="bindAddresses">The configured addresses; empty for loopback plus the home-network addresses of the interfaces.</param>
    /// <param name="interfaceAddresses">The unicast addresses of the machine's network interfaces.</param>
    /// <param name="trustCgnatVpn">Whether the CGNAT VPN ranges (<c>100.64.0.0/10</c>, <c>fd7a:115c:a1e0::/48</c>) count as the home network (<see cref="AdminListenerOptions.TrustCgnatVpn"/>).</param>
    /// <returns>URLs such as <c>http://localhost:8791</c> and <c>http://192.168.1.20:8791</c>.</returns>
    public static IReadOnlyList<string> GetUrls(int port, IReadOnlyList<string> bindAddresses, IEnumerable<IPAddress> interfaceAddresses, bool trustCgnatVpn)
    {
        ArgumentNullException.ThrowIfNull(bindAddresses);
        ArgumentNullException.ThrowIfNull(interfaceAddresses);

        if (bindAddresses.Count > 0)
        {
            // The validator has refused anything else, so every entry parses here.
            return bindAddresses
                .Select(each => TryParseBindAddress(each, trustCgnatVpn, out var address) ? Url(address, port) : throw new ArgumentException($"'{each}' is not a home-network address.", nameof(bindAddresses)))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        // "localhost" binds both loopback addresses and tolerates a machine without IPv6.
        var urls = new List<string> { string.Create(CultureInfo.InvariantCulture, $"http://localhost:{port}") };
        urls.AddRange(interfaceAddresses
            .Select(LocalNetworks.Normalize)
            .Where(each => IsBindable(each, trustCgnatVpn) && !IPAddress.IsLoopback(each))
            .Distinct()
            .OrderBy(each => each.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .Select(each => Url(each, port)));
        return urls;
    }

    /// <summary>Reads one configured address: a single home-network address, not a wildcard, a network, or a name.</summary>
    /// <param name="text">The configured text.</param>
    /// <param name="trustCgnatVpn">Whether the CGNAT VPN ranges (<c>100.64.0.0/10</c>, <c>fd7a:115c:a1e0::/48</c>) count as the home network (<see cref="AdminListenerOptions.TrustCgnatVpn"/>).</param>
    /// <param name="address">The address, when it is one.</param>
    /// <returns><c>true</c> when the administration may listen on it.</returns>
    public static bool TryParseBindAddress(string? text, bool trustCgnatVpn, out IPAddress address)
    {
        address = IPAddress.None;
        if (string.IsNullOrWhiteSpace(text) || !IPAddress.TryParse(text.Trim().Trim('[', ']'), out var parsed))
        {
            return false;
        }

        parsed = LocalNetworks.Normalize(parsed);
        if (!IsBindable(parsed, trustCgnatVpn))
        {
            return false;
        }

        address = parsed;
        return true;
    }

    /// <summary>Gets the unicast addresses of every interface that is up, virtual bridges included (a web admin in its own container reaches the server over one).</summary>
    /// <returns>The addresses; empty when the platform does not let the process read its interfaces.</returns>
    public static IPAddress[] GetInterfaceAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(each => each.OperationalStatus == OperationalStatus.Up)
                .SelectMany(each => each.GetIPProperties().UnicastAddresses)
                .Select(each => each.Address)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            // Without the interfaces the administration still answers on loopback.
            return [];
        }
    }

    // Link-local addresses need a zone and change with every cable; a wildcard would be every interface.
    /// <summary>
    /// Tells whether an address belongs to a CGNAT VPN: the shared address space <c>100.64.0.0/10</c> (carrier-grade NAT,
    /// Tailscale's IPv4) or Tailscale's IPv6 prefix <c>fd7a:115c:a1e0::/48</c>, which lies inside the unique local range.
    /// </summary>
    /// <param name="address">The address; an IPv4 address mapped to IPv6 counts as the IPv4 address.</param>
    /// <returns><c>true</c> for a CGNAT VPN address.</returns>
    public static bool IsCgnat(IPAddress address)
    {
        var normal = LocalNetworks.Normalize(address);
        return Array.Exists(CgnatVpn, network => network.Contains(normal));
    }

    private static bool IsBindable(IPAddress address, bool trustCgnatVpn) =>
        LocalNetworks.Contains(address)
        && (trustCgnatVpn || !IsCgnat(address))
        && !address.IsIPv6LinkLocal
        && !IPNetwork.Parse("169.254.0.0/16").Contains(address)
        && !address.Equals(IPAddress.Any)
        && !address.Equals(IPAddress.IPv6Any);

    private static string Url(IPAddress address, int port) =>
        string.Create(CultureInfo.InvariantCulture, $"http://{(address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString())}:{port}");
}
