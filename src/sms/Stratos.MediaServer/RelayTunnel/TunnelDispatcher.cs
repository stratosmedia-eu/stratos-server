// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Plugins;
using Stratos.Plugin.JellyfinCompat;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// Hands each checked tunnel connection to the listener of the port it stands for (<c>TUNNEL.md</c> section 7): the
/// Jellyfin-compatible port, or the first plain-HTTP port that is neither that nor the administration port. Never the
/// administration port (D-37): a tunnel is a remote connection whatever it asks for.
/// </summary>
/// <param name="admin">The administration listener's settings.</param>
/// <param name="services">The services, for the plugin catalog, the Jellyfin-compatible port, and the server's addresses.</param>
internal sealed class TunnelDispatcher(IOptions<AdminListenerOptions> admin, IServiceProvider services)
{
    private readonly Lock _lock = new();
    private readonly List<TunnelListener> _listeners = [];

    /// <summary>Adds a listener that can take tunnels.</summary>
    /// <param name="listener">The listener.</param>
    public void Add(TunnelListener listener)
    {
        lock (_lock)
        {
            _listeners.Add(listener);
        }
    }

    /// <summary>Removes a listener that stops accepting.</summary>
    /// <param name="listener">The listener.</param>
    public void Remove(TunnelListener listener)
    {
        lock (_lock)
        {
            _listeners.Remove(listener);
        }
    }

    /// <summary>Queues a connection on the listener of its target and gives it that port as its local address.</summary>
    /// <param name="connection">The checked connection.</param>
    /// <param name="target">The port it stands for.</param>
    /// <returns><c>false</c> when no listener serves that target (the caller ends the connection).</returns>
    public bool TryDispatch(TunnelConnection connection, TunnelTarget target)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var adminPort = admin.Value.HttpPort;
        var compatPort = GetCompatPort();
        var excluded = GetExcludedPorts();
        TunnelListener? chosen;
        lock (_lock)
        {
            chosen = target == TunnelTarget.JellyfinCompat
                ? (compatPort is { } port ? _listeners.Find(listener => listener.Port == port) : null)
                : _listeners.Find(listener => listener.Port != compatPort && !excluded.Contains(listener.Port));
        }

        if (chosen is null || chosen.Port == adminPort || chosen.Port == 0)
        {
            return false;
        }

        connection.LocalEndPoint = new IPEndPoint(TunnelAddresses.Local, chosen.Port);
        return chosen.TryOffer(connection);
    }

    private int? GetCompatPort()
    {
        var catalog = services.GetService<PluginCatalog>();
        var configuration = services.GetService<IConfiguration>();
        if (catalog is null || configuration is null || BuiltInPlugins.GetOwnPorts(catalog, configuration).Count == 0)
        {
            return null;
        }

        return services.GetService<IOptions<JellyfinCompatOptions>>()?.Value.HttpPort;
    }

    /// <summary>The ports a Stratos-API tunnel never goes to: the administration port, and every HTTPS port (the tunnel is TLS already).</summary>
    private HashSet<int> GetExcludedPorts()
    {
        var ports = new HashSet<int> { admin.Value.HttpPort };
        var addresses = services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        foreach (var address in addresses)
        {
            try
            {
                var binding = BindingAddress.Parse(address);
                if (string.Equals(binding.Scheme, "https", StringComparison.OrdinalIgnoreCase))
                {
                    ports.Add(binding.Port);
                }
            }
            catch (FormatException)
            {
                // Not an address Kestrel would take; it serves nothing.
            }
        }

        return ports;
    }
}
