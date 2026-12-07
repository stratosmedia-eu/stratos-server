// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.MediaServer.Network;

/// <summary>The configured reverse proxies (<see cref="NetworkOptions.TrustedProxies"/>), parsed once.</summary>
internal sealed class TrustedProxies
{
    private readonly IPNetwork[] _networks;

    /// <summary>Initializes a new instance of the <see cref="TrustedProxies"/> class.</summary>
    /// <param name="entries">Addresses and networks (CIDR); every entry must pass <see cref="TryParse"/>.</param>
    /// <exception cref="ArgumentException">Thrown when an entry is neither an address nor a network.</exception>
    public TrustedProxies(IEnumerable<string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var networks = new List<IPNetwork>();
        foreach (var entry in entries)
        {
            if (!TryParse(entry, out var network))
            {
                throw new ArgumentException($"'{entry}' is neither an IP address nor a network.", nameof(entries));
            }

            networks.Add(network);
        }

        _networks = [.. networks];
    }

    /// <summary>Gets a value indicating whether no proxy is trusted.</summary>
    public bool IsEmpty => _networks.Length == 0;

    /// <summary>Tells whether an address belongs to a trusted proxy.</summary>
    /// <param name="address">The address of a connection or of a hop in a forwarding header.</param>
    /// <returns><c>true</c> when one of the configured entries contains the address.</returns>
    public bool Contains(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var normal = LocalNetworks.Normalize(address);
        return Array.Exists(_networks, network => network.Contains(normal));
    }

    /// <summary>Parses one entry: an address (<c>192.168.1.2</c>, <c>::1</c>) or a network (<c>172.18.0.0/16</c>).</summary>
    /// <param name="entry">The configured text.</param>
    /// <param name="network">The parsed network; a single address becomes a network of one.</param>
    /// <returns><c>true</c> when the entry is valid.</returns>
    public static bool TryParse(string? entry, out IPNetwork network)
    {
        network = default;
        var text = entry?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (!text.Contains('/', StringComparison.Ordinal))
        {
            if (!IPAddress.TryParse(text, out var address))
            {
                return false;
            }

            var single = LocalNetworks.Normalize(address);
            network = new IPNetwork(single, single.AddressFamily == AddressFamily.InterNetwork ? 32 : 128);
            return true;
        }

        // A network with host bits (10.0.0.1/8) is most likely a typo; it is refused rather than widened silently.
        if (!IPNetwork.TryParse(text, out var parsed)
            || !IPAddress.TryParse(text.AsSpan(0, text.IndexOf('/', StringComparison.Ordinal)), out var written)
            || !parsed.BaseAddress.Equals(written))
        {
            return false;
        }

        network = parsed;
        return true;
    }
}
