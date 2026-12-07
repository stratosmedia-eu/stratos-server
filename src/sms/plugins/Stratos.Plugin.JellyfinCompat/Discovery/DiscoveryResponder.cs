// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Server;

namespace Stratos.Plugin.JellyfinCompat.Discovery;

/// <summary>Answers the discovery broadcasts of Jellyfin clients, so they find the server without typing an address.</summary>
/// <remarks>
/// A port that is already taken (a Jellyfin server on the same machine) is not an error: the responder logs
/// it and stays off, and clients are given the address by hand.
/// </remarks>
/// <param name="options">The plugin options.</param>
/// <param name="server">What the server says about itself.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DiscoveryResponder(
    IOptions<JellyfinCompatOptions> options,
    IServerDescription server,
    ILogger<DiscoveryResponder> logger) : BackgroundService
{
    /// <summary>The most answers sent in one second; a real network has a handful of clients asking at once.</summary>
    internal const int MaxAnswersPerSecond = 20;

    private UdpClient? _udp;
    private long _windowStart;
    private int _answersInWindow;

    /// <summary>Gets the endpoint the responder listens on, or <c>null</c> when it is switched off or could not bind.</summary>
    public IPEndPoint? LocalEndPoint => _udp?.Client.LocalEndPoint as IPEndPoint;

    /// <inheritdoc/>
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // Bound here, not in ExecuteAsync, so that the port is open (or known to be taken) once the host has started.
        var discovery = options.Value.Discovery;
        if (discovery.Enabled)
        {
            try
            {
                _udp = Bind(discovery.Port);
                LogListening(logger, discovery.Port);
            }
            catch (SocketException exception)
            {
                LogPortUnavailable(logger, discovery.Port, exception.SocketErrorCode);
            }
        }

        return base.StartAsync(cancellationToken);
    }

    /// <summary>
    /// Opens the port for IPv4 and IPv6 senders (one dual-mode socket), or for IPv4 alone on a machine without IPv6.
    /// </summary>
    /// <param name="port">The UDP port.</param>
    /// <returns>The bound socket.</returns>
    /// <exception cref="SocketException">Thrown when the port cannot be opened, for example because it is taken.</exception>
    internal static UdpClient Bind(int port)
    {
        if (Socket.OSSupportsIPv6)
        {
            UdpClient? dual = null;
            try
            {
                dual = new UdpClient(AddressFamily.InterNetworkV6);
                dual.Client.DualMode = true;
                dual.Client.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
                return dual;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.AddressNotAvailable)
            {
                // IPv6 is compiled in but switched off (a container without IPv6): IPv4 alone below.
                dual?.Dispose();
            }
            catch (SocketException)
            {
                dual?.Dispose();
                throw;
            }
        }

        var udp = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            return udp;
        }
        catch (SocketException)
        {
            udp.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        _udp?.Dispose();
        base.Dispose();
    }

    /// <summary>Works out the address to hand to a client: the published one, or this machine's address on the client's network.</summary>
    /// <param name="settings">The plugin options.</param>
    /// <param name="client">The sender of the question.</param>
    /// <returns>The address of the compat API.</returns>
    internal static string GetAddressFor(JellyfinCompatOptions settings, IPEndPoint client)
    {
        if (settings.PublishedUrl is { } published)
        {
            return published.TrimEnd('/');
        }

        // An IPv4 sender on the dual-mode socket arrives as an IPv4-mapped IPv6 address.
        var target = client.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(client.Address.MapToIPv4(), client.Port) : client;

        // Connecting a UDP socket sends nothing; it only makes the system pick the interface that reaches the client.
        using var probe = new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        probe.Connect(target);
        var local = ((IPEndPoint)probe.LocalEndPoint!).Address;
        if (local.AddressFamily == AddressFamily.InterNetwork)
        {
            return $"http://{local}:{settings.HttpPort}";
        }

        // The zone of a link-local address (fe80::1%2) is this machine's interface number and means nothing to the client.
        local.ScopeId = 0;
        return $"http://[{local}]:{settings.HttpPort}";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_udp is not { } udp)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var received = await udp.ReceiveAsync(stoppingToken).ConfigureAwait(false);
                var client = received.RemoteEndPoint;
                if (!DiscoveryProtocol.IsQuestion(received.Buffer) || !DiscoveryProtocol.IsLocalNetwork(client.Address) || !TryTakeAnswer())
                {
                    continue;
                }

                var address = GetAddressFor(options.Value, client);
                await udp.SendAsync(DiscoveryProtocol.CreateAnswer(address, server.Id, server.Name), client, stoppingToken).ConfigureAwait(false);
                LogAnswered(logger);
            }
            catch (SocketException exception)
            {
                // One datagram that cannot be read or answered (an unreachable sender) must not end discovery.
                LogSocketError(logger, exception.SocketErrorCode);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    /// <summary>Counts an answer against the limit, so a flood of questions costs a comparison each and nothing more.</summary>
    private bool TryTakeAnswer()
    {
        var now = Environment.TickCount64;
        if (now - _windowStart >= 1000)
        {
            _windowStart = now;
            _answersInWindow = 0;
        }

        return ++_answersInWindow <= MaxAnswersPerSecond;
    }

    [LoggerMessage(EventId = 4110, Level = LogLevel.Information, Message = "Answering Jellyfin client discovery on UDP port {Port}")]
    private static partial void LogListening(ILogger logger, int port);

    [LoggerMessage(EventId = 4111, Level = LogLevel.Warning, Message = "Jellyfin client discovery is off: UDP port {Port} is not available ({Reason}). Clients can still be given the server address by hand.")]
    private static partial void LogPortUnavailable(ILogger logger, int port, SocketError reason);

    [LoggerMessage(EventId = 4112, Level = LogLevel.Debug, Message = "A discovery question was answered.")]
    private static partial void LogAnswered(ILogger logger);

    [LoggerMessage(EventId = 4113, Level = LogLevel.Debug, Message = "Discovery datagram failed: {Reason}")]
    private static partial void LogSocketError(ILogger logger, SocketError reason);
}
