// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Identity;
using Stratos.Relay.Protocol;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// Keeps the server registered on its relay (<c>Stratos:Relay</c>, PoC job P3) through <see cref="RelayServerConnection"/>,
/// sends it the allowed device keys, and serves the tunnels it announces (<c>TUNNEL.md</c> 6.2): refused beyond the server's
/// own limits, otherwise joined and handed to <see cref="TunnelAcceptor"/> in the background. Hole-punching sessions are not
/// served yet: each is closed at once.
/// </summary>
internal sealed partial class RelayConnectorService : BackgroundService, IRelayTunnelHandler, IRelayServerSessions
{
    private readonly IOptions<RelayTunnelOptions> _options;
    private readonly IServerIdentity _identity;
    private readonly TunnelAcceptor _acceptor;
    private readonly TimeProvider _time;
    private readonly ILogger<RelayConnectorService> _logger;
    private RelayServerConnection? _connection;
    private CancellationToken _stopping;

    /// <summary>Creates the service.</summary>
    /// <param name="options">The connector's settings.</param>
    /// <param name="identity">The server's identity, which registers on the relay.</param>
    /// <param name="acceptor">The server's end of each tunnel.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger.</param>
    public RelayConnectorService(IOptions<RelayTunnelOptions> options, IServerIdentity identity, TunnelAcceptor acceptor, TimeProvider time, ILogger<RelayConnectorService> logger)
    {
        _options = options;
        _identity = identity;
        _acceptor = acceptor;
        _time = time;
        _logger = logger;
    }

    /// <summary>Gets the relay connection while the service runs, for tests and status.</summary>
    internal RelayServerConnection? Connection => Volatile.Read(ref _connection);

    /// <inheritdoc/>
    public ValueTask OnTunnelOpenAsync(TunnelOpen open, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (Connection is not { } connection)
        {
            return ValueTask.CompletedTask;
        }

        if (_acceptor.TryReserve(open.ClientKey) is not { } slot)
        {
            return RefuseAsync(connection, open, cancellationToken);
        }

        // The decision is made; the join and the TLS handshake must not hold up the signaling receive loop.
        _ = Task.Run(() => JoinAsync(connection, open, slot), CancellationToken.None);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async ValueTask OnSessionOpenAsync(SessionOpen open, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (Connection is { } connection)
        {
            await connection.SendAsync(new SessionClose(open.Session, SessionCloseReasons.Closed), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public ValueTask OnOfferAsync(SignalOffer offer, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask OnCandidatesAsync(SignalCandidates candidates, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask OnPunchStartAsync(PunchStart start, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask OnSessionClosedAsync(SessionClose close, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _options.Value;
        if (!options.IsConfigured)
        {
            return;
        }

        _stopping = stoppingToken;
        var relayUri = new Uri(options.Url!);
        var relayId = options.GetRelayId()!;
        if (relayUri.Scheme == "ws")
        {
            LogPlainWebSocket(_logger, relayId);
        }

        var settings = new RelayServerSettings(relayUri, relayId, _identity.Id)
        {
            AllowedCapabilities = options.GetAllowedCapabilities(),
            AccessSecret = string.IsNullOrEmpty(options.AccessSecret) ? null : new RelayAccessSecret(options.AccessSecret),
            ConfigureSocket = string.IsNullOrEmpty(options.CertificatePin) ? null : PinCertificate(options.CertificatePin),
        };
        var connection = new RelayServerConnection(settings, _identity.IdentityKey, this, _time, this);
        await using (connection.ConfigureAwait(false))
        {
            await connection.SetAllowedClientsAsync(_acceptor.AllowedDeviceKeys, stoppingToken).ConfigureAwait(false);
            Volatile.Write(ref _connection, connection);
            LogStarted(_logger, relayId, options.AllowMediaRelay, _acceptor.AllowedDeviceKeys.Count);
            try
            {
                await connection.RunAsync(stoppingToken).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref _connection, null);
            }
        }
    }

    /// <summary>Accepts exactly the pinned key (SHA-256 of the certificate's <c>SubjectPublicKeyInfo</c>), whatever the chain says.</summary>
    private static Action<ClientWebSocketOptions> PinCertificate(string pin)
    {
        RelayEncoding.TryDecodeExact(pin, SHA256.HashSizeInBytes, out var expected);
        return socket => socket.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
        {
            if (certificate is null || expected is null)
            {
                return false;
            }

            using var parsed = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(parsed.PublicKey.ExportSubjectPublicKeyInfo()), expected);
        };
    }

    private static async ValueTask RefuseAsync(RelayServerConnection connection, TunnelOpen open, CancellationToken cancellationToken) =>
        await connection.SendAsync(new TunnelRefuse(open.Tunnel), cancellationToken).ConfigureAwait(false);

    private async Task JoinAsync(RelayServerConnection connection, TunnelOpen open, IDisposable slot)
    {
        var handedOver = false;
        try
        {
            RelayOutcome<Stratos.Relay.Protocol.Tunnel.RelayTunnel> outcome;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stopping))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(_options.Value.HandshakeTimeoutSeconds));
                outcome = await connection.JoinAsync(open, configureSocket: null, timeout.Token).ConfigureAwait(false);
            }

            if (outcome is not { IsSuccess: true, Value: { } tunnel })
            {
                LogJoinRefused(_logger, outcome.Error?.Code ?? RelayErrorCodes.NotAvailable);
                return;
            }

            handedOver = true;
            await _acceptor.AcceptAsync(tunnel, open, slot, _stopping).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or IOException)
        {
            LogJoinRefused(_logger, "unreachable");
        }
        finally
        {
            if (!handedOver)
            {
                slot.Dispose();
            }
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The relay connector uses relay {RelayId} (media relay allowed: {MediaRelay}, {DeviceKeys} device keys).")]
    private static partial void LogStarted(ILogger logger, string relayId, bool mediaRelay, int deviceKeys);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The relay connector talks to relay {RelayId} over plain ws:// (Stratos:Relay:AllowPlainWebSocket). Tunnels stay encrypted end to end, but the signaling is readable on the path; use wss:// outside development.")]
    private static partial void LogPlainWebSocket(ILogger logger, string relayId);

    [LoggerMessage(EventId = 3, Level = LogLevel.Debug, Message = "Joining a relay tunnel failed ({Code}).")]
    private static partial void LogJoinRefused(ILogger logger, string code);
}
