// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Plugins;

namespace Stratos.MediaServer.Network;

/// <summary>The addresses of the native API on the home network, from the listening addresses and the machine's network interfaces.</summary>
/// <param name="server">The web server, for the addresses it listens on.</param>
/// <param name="catalog">The plugins, for the ports that belong to a plugin (they are not the native API).</param>
/// <param name="configuration">The configuration, for the plugins' ports.</param>
/// <param name="admin">The administration options: its port is not the native API either.</param>
internal sealed class LocalUrls(IServer server, PluginCatalog catalog, IConfiguration configuration, IOptions<AdminListenerOptions> admin)
{
    /// <summary>The most addresses reported; a machine with many virtual interfaces would otherwise list them all.</summary>
    public const int MaxCount = 8;

    /// <summary>Gets the addresses clients on the home network can reach the native API at.</summary>
    /// <returns>URLs such as <c>http://192.168.1.20:8790</c>, IPv4 first; empty when the server listens on loopback only.</returns>
    public IReadOnlyList<string> Get()
    {
        var listening = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        return Build(listening, [.. BuiltInPlugins.GetOwnPorts(catalog, configuration), admin.Value.HttpPort], GetInterfaceAddresses());
    }

    /// <summary>
    /// Gets the addresses clients on the home network can reach the native API at, also before the server listens:
    /// then the addresses it is configured to listen on (<c>urls</c>, <c>Kestrel:Endpoints</c>) stand for the real ones.
    /// </summary>
    /// <returns>As <see cref="Get"/>; a port of <c>0</c> (picked when the server starts) gives no address before the start.</returns>
    public IReadOnlyList<string> GetAtStartup()
    {
        var listening = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        IEnumerable<string> addresses = listening is { Count: > 0 } ? listening : GetConfiguredAddresses(configuration);
        return Build(addresses, [.. BuiltInPlugins.GetOwnPorts(catalog, configuration), admin.Value.HttpPort], GetInterfaceAddresses())
            .Where(url => !url.EndsWith(":0", StringComparison.Ordinal))
            .ToArray();
    }

    /// <summary>Reads the addresses the server is configured to listen on.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The entries of <c>urls</c> and the <c>Url</c> of every <c>Kestrel:Endpoints</c> entry.</returns>
    internal static IReadOnlyList<string> GetConfiguredAddresses(IConfiguration configuration) =>
    [
        .. (configuration[WebHostDefaults.ServerUrlsKey] ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        .. configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(endpoint => endpoint["Url"]).OfType<string>(),
    ];

    /// <summary>Builds the URLs: a wildcard listening address stands for every home-network address of the machine.</summary>
    /// <param name="listening">The addresses the server listens on, such as <c>http://[::]:8790</c>.</param>
    /// <param name="excludedPorts">Ports that belong to a plugin or to the administration.</param>
    /// <param name="interfaceAddresses">The unicast addresses of the machine's network interfaces.</param>
    /// <returns>The URLs, without loopback and IPv6 link-local addresses (those need a zone to be usable), at most <see cref="MaxCount"/>.</returns>
    public static IReadOnlyList<string> Build(IEnumerable<string> listening, IReadOnlyList<int> excludedPorts, IEnumerable<IPAddress> interfaceAddresses)
    {
        ArgumentNullException.ThrowIfNull(listening);
        ArgumentNullException.ThrowIfNull(excludedPorts);
        ArgumentNullException.ThrowIfNull(interfaceAddresses);

        var usable = interfaceAddresses.Select(LocalNetworks.Normalize).Where(IsUsable).Distinct().ToArray();
        var found = new List<(IPAddress Address, string Url)>();
        foreach (var text in listening)
        {
            BindingAddress binding;
            try
            {
                binding = BindingAddress.Parse(text);
            }
            catch (FormatException)
            {
                continue;
            }

            if (excludedPorts.Contains(binding.Port) || binding.IsUnixPipe || binding.IsNamedPipe)
            {
                continue;
            }

            var host = binding.Host.Trim('[', ']');
            IEnumerable<IPAddress> addresses = host switch
            {
                "*" or "+" or "::" => usable,
                "0.0.0.0" => usable.Where(each => each.AddressFamily == AddressFamily.InterNetwork),
                _ when IPAddress.TryParse(host, out var bound) && IsUsable(LocalNetworks.Normalize(bound)) => [LocalNetworks.Normalize(bound)],
                _ => [],
            };

            foreach (var address in addresses)
            {
                var name = address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
                found.Add((address, string.Create(CultureInfo.InvariantCulture, $"{binding.Scheme}://{name}:{binding.Port}")));
            }
        }

        return found
            .OrderBy(each => each.Address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .Select(each => each.Url)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxCount)
            .ToArray();
    }

    private static bool IsUsable(IPAddress address) =>
        LocalNetworks.Contains(address) && !IPAddress.IsLoopback(address) && !address.IsIPv6LinkLocal;

    // Names only, case-sensitive (Linux names are lower case, so "veth" never matches "vEthernet"): a description such as "Microsoft Hyper-V Network Adapter" is also the only real network card of a
    // Windows server running in a Hyper-V VM, and "vEthernet (External)" is a Hyper-V host's way onto the LAN.
    private static readonly string[] _virtualNamePrefixes =
    [
        "docker", "br-", "veth", "virbr", "lxcbr", "lxdbr", "podman", "cni", "flannel", "cali", "vmnet", "vboxnet",
        "vEthernet (WSL", "vEthernet (Default Switch)", "vEthernet (DockerNAT)", "VMware Network Adapter", "VirtualBox Host-Only",
    ];

    /// <summary>
    /// Tells whether a network interface is a container or virtual-machine bridge, whose addresses (such as Docker's
    /// <c>172.17.0.1</c>) only the host itself can reach.
    /// </summary>
    /// <param name="name">The interface name, such as <c>docker0</c>, <c>br-1a2b3c</c>, or <c>vEthernet (WSL)</c>.</param>
    /// <returns><c>true</c> for a virtual bridge or virtual ethernet interface.</returns>
    internal static bool IsVirtualInterface(string name) =>
        _virtualNamePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    internal static IPAddress[] GetInterfaceAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(each => each.OperationalStatus == OperationalStatus.Up && each.NetworkInterfaceType != NetworkInterfaceType.Loopback
                    && !IsVirtualInterface(each.Name))
                .SelectMany(each => each.GetIPProperties().UnicastAddresses)
                .Select(each => each.Address)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            // Some platforms do not let a process read its interfaces; the server then reports no local address.
            return [];
        }
    }
}
