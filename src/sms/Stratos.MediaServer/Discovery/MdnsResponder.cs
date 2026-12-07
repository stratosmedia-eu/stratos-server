// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using Stratos.Core.Server;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Setup;

namespace Stratos.MediaServer.Discovery;

/// <summary>
/// Announces the server on the local network by mDNS/DNS-SD and answers queries for it (CLI-CORE-03, SSM-02.4): IPv4,
/// UDP 5353 shared with the system's responder (Avahi, Bonjour) through address reuse. mDNS only finds a server; it never
/// authenticates (D-16): the setup still needs its code and a sign-in its password.
/// </summary>
/// <remarks>
/// The claim state, name, port and addresses are read again every few seconds; a change sends a goodbye for the old
/// records (TTL 0) and a new announcement, so a server that was just claimed stops offering the setup at once.
/// </remarks>
internal sealed partial class MdnsResponder(
    MdnsOptions options,
    IServerDescription server,
    SetupState setup,
    LocalUrls localUrls,
    IOptions<StratosOptions> stratos,
    IHostApplicationLifetime lifetime,
    ILogger<MdnsResponder> logger) : BackgroundService
{
    public const int Port = 5353;

    internal const int MaxResponsesPerSecond = 20;

    public static readonly IPAddress Group = IPAddress.Parse("224.0.0.251");

    private static readonly TimeSpan _statePoll = TimeSpan.FromSeconds(5);
    private static readonly IPEndPoint _groupEndPoint = new(Group, Port);

    private UdpClient? _udp;
    private volatile StratosAdvertisement? _current;
    private long _windowStart;
    private int _responsesInWindow;

    /// <summary>Gets the records announced now, or <see langword="null"/> before the first announcement or when off.</summary>
    public StratosAdvertisement? Current => _current;

    public override void Dispose()
    {
        _udp?.Dispose();
        base.Dispose();
    }

    internal static UdpClient Bind()
    {
        var udp = new UdpClient(AddressFamily.InterNetwork) { ExclusiveAddressUse = false };
        try
        {
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            udp.MulticastLoopback = true;
            var joined = 0;
            foreach (var address in MulticastAddresses())
            {
                try
                {
                    udp.JoinMulticastGroup(Group, address);
                    joined++;
                }
                catch (SocketException)
                {
                    // An interface that refuses the group (a VPN tunnel) is left out; the others still work.
                }
            }

            if (joined == 0)
            {
                udp.JoinMulticastGroup(Group);
            }

            return udp;
        }
        catch (SocketException)
        {
            udp.Dispose();
            throw;
        }
    }

    internal static IReadOnlyList<IPAddress> MulticastAddresses() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.SupportsMulticast && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            return;
        }

        // The port and addresses are known once Kestrel listens.
        if (!await WaitForStartAsync(stoppingToken).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            _udp = Bind();
        }
        catch (SocketException exception)
        {
            LogUnavailable(logger, Port, exception.SocketErrorCode);
            return;
        }

        var udp = _udp;
        var receiving = ReceiveAsync(udp, stoppingToken);
        try
        {
            string? announcedKey = null;
            while (!stoppingToken.IsCancellationRequested)
            {
                var next = await BuildAsync(stoppingToken).ConfigureAwait(false);
                var key = Key(next);
                if (key != announcedKey)
                {
                    if (_current is { } previous)
                    {
                        await SendAsync(udp, MdnsWire.WriteResponse(previous.All(goodbye: true), []), _groupEndPoint).ConfigureAwait(false);
                    }

                    _current = next;
                    announcedKey = key;
                    LogAnnouncing(logger, next.Instance, next.IsClaimed);

                    // Twice, a second apart (RFC 6762 §8.3), so a packet lost on Wi-Fi does not hide the server.
                    await SendAsync(udp, MdnsWire.WriteResponse(next.All(), []), _groupEndPoint).ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
                    await SendAsync(udp, MdnsWire.WriteResponse(next.All(), []), _groupEndPoint).ConfigureAwait(false);
                }

                await Task.Delay(_statePoll, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping: the goodbye follows.
        }
        finally
        {
            if (_current is { } last)
            {
                await SendAsync(udp, MdnsWire.WriteResponse(last.All(goodbye: true), []), _groupEndPoint).ConfigureAwait(false);
            }

            try
            {
                await receiving.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The receive loop ends with the host.
            }
        }
    }

    private static string Key(StratosAdvertisement advertisement) =>
        string.Join('|', advertisement.All().Select(record => $"{record.Name}/{record.Type}/{Convert.ToHexString(record.Data)}"));

    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        try
        {
            await started.Task.ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<StratosAdvertisement> BuildAsync(CancellationToken cancellationToken)
    {
        var claimed = !await setup.IsRequiredAsync(cancellationToken).ConfigureAwait(false);
        var urls = localUrls.Get()
            .Select(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null)
            .OfType<Uri>()
            .Where(uri => uri.Scheme == Uri.UriSchemeHttp)
            .ToArray();
        var port = urls.Length > 0 ? urls[0].Port : stratos.Value.HttpPort;
        var addresses = urls
            .Where(uri => uri.Port == port)
            .Select(uri => IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) ? address : null)
            .OfType<IPAddress>()
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
            .Distinct()
            .ToArray();
        return new StratosAdvertisement(
            server.Id,
            server.Name,
            server.Version,
            (ushort)port,
            addresses.Length > 0 ? addresses : MulticastAddresses(),
            claimed);
    }

    private async Task ReceiveAsync(UdpClient udp, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (SocketException exception)
            {
                // An ICMP error from an earlier send surfaces here on some systems; the socket keeps working.
                LogReceiveFailed(logger, exception.SocketErrorCode);
                continue;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (_current is not { } advertisement || !MdnsWire.TryReadQuery(received.Buffer, out var id, out var questions))
            {
                continue;
            }

            var (answers, additional) = advertisement.Answer(questions);
            if (answers.Count == 0 || !TakeResponseSlot())
            {
                continue;
            }

            if (received.RemoteEndPoint.Port != Port)
            {
                // A legacy unicast query (RFC 6762 §6.7): a one-shot resolver gets a plain DNS answer with its ID and questions.
                await SendAsync(udp, MdnsWire.WriteResponse(answers, additional, id, questions), received.RemoteEndPoint).ConfigureAwait(false);
            }
            else
            {
                var unicast = questions.All(question => question.WantsUnicast);
                await SendAsync(udp, MdnsWire.WriteResponse(answers, additional), unicast ? received.RemoteEndPoint : _groupEndPoint).ConfigureAwait(false);
            }
        }
    }

    private bool TakeResponseSlot()
    {
        // At most a few answers a second, so a flood of queries cannot turn the server into a multicast amplifier.
        var now = Environment.TickCount64;
        if (now - _windowStart >= 1000)
        {
            _windowStart = now;
            _responsesInWindow = 0;
        }

        return ++_responsesInWindow <= MaxResponsesPerSecond;
    }

    private async Task SendAsync(UdpClient udp, byte[] packet, IPEndPoint target)
    {
        try
        {
            await udp.SendAsync(packet, target).ConfigureAwait(false);
        }
        catch (SocketException exception)
        {
            LogSendFailed(logger, target.Port, exception.SocketErrorCode);
        }
        catch (ObjectDisposedException)
        {
            // The host stopped while sending.
        }
    }

    [LoggerMessage(EventId = 4300, Level = LogLevel.Warning, Message = "mDNS discovery is off: UDP port {Port} could not be opened ({Error}). Clients find the server by its address instead.")]
    private static partial void LogUnavailable(ILogger logger, int port, SocketError error);

    [LoggerMessage(EventId = 4301, Level = LogLevel.Information, Message = "Announcing {Instance} on the local network by mDNS (claimed: {Claimed}).")]
    private static partial void LogAnnouncing(ILogger logger, DnsName instance, bool claimed);

    [LoggerMessage(EventId = 4302, Level = LogLevel.Debug, Message = "mDNS receive failed ({Error}).")]
    private static partial void LogReceiveFailed(ILogger logger, SocketError error);

    [LoggerMessage(EventId = 4303, Level = LogLevel.Debug, Message = "mDNS send to port {Port} failed ({Error}).")]
    private static partial void LogSendFailed(ILogger logger, int port, SocketError error);
}
