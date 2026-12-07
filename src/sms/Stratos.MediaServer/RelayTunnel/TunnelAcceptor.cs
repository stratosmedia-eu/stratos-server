// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Identity;
using Stratos.Relay.Protocol;
using Stratos.Relay.Protocol.Tunnel;
using JoinedTunnel = Stratos.Relay.Protocol.Tunnel.RelayTunnel;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// The server's end of each tunnel (<c>TUNNEL.md</c> sections 4 and 6.2): its own limits, the TLS 1.3 handshake with the
/// identity-bound certificate, the check of the device's certificate against the server's own key list and the key the
/// relay named, and the hand-over to Kestrel. No byte reaches the HTTP stack before every check passed.
/// </summary>
internal sealed partial class TunnelAcceptor
{
    private readonly IOptions<RelayTunnelOptions> _options;
    private readonly IServerIdentity _identity;
    private readonly ServerTunnelCertificate _certificate;
    private readonly TunnelDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger<TunnelAcceptor> _logger;
    private readonly HashSet<string> _allowed;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _perDevice = new(StringComparer.Ordinal);
    private int _open;
    private long _warningMinute;
    private int _warningsThisMinute;

    /// <summary>Creates the acceptor.</summary>
    /// <param name="options">The connector's settings: key list, limits, timeout.</param>
    /// <param name="identity">The server's identity (its ID goes into every check).</param>
    /// <param name="certificate">The server's tunnel certificate.</param>
    /// <param name="dispatcher">Where checked connections go.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger; never given a key, an address or a tunnel's content.</param>
    public TunnelAcceptor(
        IOptions<RelayTunnelOptions> options,
        IServerIdentity identity,
        ServerTunnelCertificate certificate,
        TunnelDispatcher dispatcher,
        TimeProvider time,
        ILogger<TunnelAcceptor> logger)
    {
        _options = options;
        _identity = identity;
        _certificate = certificate;
        _dispatcher = dispatcher;
        _time = time;
        _logger = logger;
        _allowed = new HashSet<string>(options.Value.DeviceKeys, StringComparer.Ordinal);
    }

    /// <summary>Gets the device keys the server allows (its own list, <c>TUNNEL.md</c> 4.4).</summary>
    public IReadOnlyCollection<string> AllowedDeviceKeys => _allowed;

    /// <summary>Gets how many tunnels are open or being set up.</summary>
    public int OpenTunnels => Volatile.Read(ref _open);

    /// <summary>Takes a place for a tunnel within the server's limits (<c>TUNNEL.md</c> 6.2 point 3).</summary>
    /// <param name="deviceKey">The device key the relay named.</param>
    /// <returns>The place, to dispose when the tunnel ends; <c>null</c> when a limit is reached or the key is not allowed.</returns>
    public IDisposable? TryReserve(string deviceKey)
    {
        ArgumentNullException.ThrowIfNull(deviceKey);
        if (!_allowed.Contains(deviceKey))
        {
            return null;
        }

        var options = _options.Value;
        lock (_lock)
        {
            var forDevice = _perDevice.GetValueOrDefault(deviceKey);
            if (_open >= options.MaxTunnels || forDevice >= options.MaxTunnelsPerDevice)
            {
                return null;
            }

            _open++;
            _perDevice[deviceKey] = forDevice + 1;
        }

        return new Slot(this, deviceKey);
    }

    /// <summary>
    /// Runs the server's TLS over a joined tunnel, checks the device, and hands the connection to Kestrel. Ends the tunnel
    /// on any failure. Owns <paramref name="tunnel"/> and <paramref name="slot"/> from here on.
    /// </summary>
    /// <param name="tunnel">The joined tunnel.</param>
    /// <param name="open">The relay's announcement: tunnel ID and the device key the relay claims.</param>
    /// <param name="slot">The tunnel's place in the limits.</param>
    /// <param name="cancellationToken">Token that ends with the server.</param>
    /// <returns><c>true</c> when the connection went to Kestrel.</returns>
    public async Task<bool> AcceptAsync(JoinedTunnel tunnel, TunnelOpen open, IDisposable slot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tunnel);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(slot);
        var tls = new SslStream(tunnel.Stream, leaveInnerStreamOpen: true);
        var handedOver = false;
        try
        {
            var check = new DeviceCheck(this, open.ClientKey, open.Tunnel);
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(_options.Value.HandshakeTimeoutSeconds));
                await tls.AuthenticateAsServerAsync(ServerOptions(check), timeout.Token).ConfigureAwait(false);
            }

            if (check.Error != TunnelCertificateError.None || !check.KeyMatches
                || tls.SslProtocol != SslProtocols.Tls13 || tls.NegotiatedApplicationProtocol != SslApplicationProtocol.Http11)
            {
                LogRefused(_logger, "handshake");
                return false;
            }

            var target = string.Equals(tls.TargetHostName, TunnelAddresses.JellyfinServerName, StringComparison.OrdinalIgnoreCase)
                ? TunnelTarget.JellyfinCompat
                : TunnelTarget.Media;
            var connection = new TunnelConnection(tls, tunnel, new TunnelConnectionFeature(open.ClientKey, target), slot, _logger);
            handedOver = true;
            if (!_dispatcher.TryDispatch(connection, target))
            {
                LogNoListener(_logger, target);
                await connection.DisposeAsync().ConfigureAwait(false);
                return false;
            }

            return true;
        }
        catch (AuthenticationException)
        {
            // A device certificate that failed the checks, another TLS version, or a peer that is not TLS at all.
            LogRefused(_logger, "tls");
            return false;
        }
        catch (Exception exception) when (exception is IOException or WebSocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The tunnel ended or the handshake took too long.
            LogRefused(_logger, "ended");
            return false;
        }
        finally
        {
            if (!handedOver)
            {
                await tls.DisposeAsync().ConfigureAwait(false);
                await tunnel.DisposeAsync().ConfigureAwait(false);
                slot.Dispose();
            }
        }
    }

    private SslServerAuthenticationOptions ServerOptions(DeviceCheck check) => new()
    {
        ServerCertificateContext = _certificate.GetCurrent(),
        ClientCertificateRequired = true,
        EnabledSslProtocols = SslProtocols.Tls13,
        ApplicationProtocols = [SslApplicationProtocol.Http11],
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        AllowRenegotiation = false,
        RemoteCertificateValidationCallback = check.Validate,
    };

    private void Release(string deviceKey)
    {
        lock (_lock)
        {
            _open--;
            if (_perDevice.TryGetValue(deviceKey, out var count) && count > 1)
            {
                _perDevice[deviceKey] = count - 1;
            }
            else
            {
                _perDevice.Remove(deviceKey);
            }
        }
    }

    /// <summary>The relay named one device and the certificate another: at most 20 warnings a minute, with the tunnel ID only.</summary>
    private void WarnRelayLied(string tunnelId)
    {
        var minute = _time.GetUtcNow().ToUnixTimeSeconds() / 60;
        lock (_lock)
        {
            if (minute != _warningMinute)
            {
                _warningMinute = minute;
                _warningsThisMinute = 0;
            }

            if (++_warningsThisMinute > 20)
            {
                return;
            }
        }

        LogKeyMismatch(_logger, tunnelId);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "A relay tunnel was refused ({Stage}).")]
    private static partial void LogRefused(ILogger logger, string stage);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The relay named another device than the one that signed tunnel {TunnelId}'s certificate; the tunnel was ended. The relay may be broken or hostile.")]
    private static partial void LogKeyMismatch(ILogger logger, string tunnelId);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "A relay tunnel for the {Target} port was ended: the server listens on no plain-HTTP address for it.")]
    private static partial void LogNoListener(ILogger logger, TunnelTarget target);

    /// <summary>The check of one device certificate (<c>TUNNEL.md</c> 4.4), with what it found.</summary>
    private sealed class DeviceCheck(TunnelAcceptor owner, string claimedKey, string tunnelId)
    {
        public TunnelCertificateError Error { get; private set; } = TunnelCertificateError.WrongKey;

        public bool KeyMatches { get; private set; }

        public bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
        {
            // The platform's chain result is ignored on purpose: the certificate is self-signed, its endorsement is what counts.
            Error = TunnelCertificate.Check(
                certificate,
                chain,
                TunnelCertificateRole.Device,
                owner._identity.Id,
                key => owner._allowed.Contains(RelayEncoding.Encode(key)),
                owner._time.GetUtcNow(),
                out var endorsingKey);
            if (Error != TunnelCertificateError.None || endorsingKey is null)
            {
                return false;
            }

            KeyMatches = RelayEncoding.TryDecodeExact(claimedKey, endorsingKey.Length, out var claimed)
                && CryptographicOperations.FixedTimeEquals(claimed, endorsingKey);
            if (!KeyMatches)
            {
                owner.WarnRelayLied(tunnelId);
            }

            return KeyMatches;
        }
    }

    private sealed class Slot(TunnelAcceptor owner, string deviceKey) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(deviceKey);
            }
        }
    }
}
