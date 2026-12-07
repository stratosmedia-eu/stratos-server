// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;
using NSec.Cryptography;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The server's side of one relay (SMRS-02.1): it dials the relay, registers, sends its allowed client keys, passes the
/// sessions on to an <see cref="IRelayServerSessions"/>, and reconnects with exponential backoff and jitter when the
/// connection ends, so a restarted relay has its servers back within seconds. Nothing the relay sends is trusted: a
/// session for a key the server does not allow, or past the session limits, is closed; a message for a session the server
/// does not have, or out of the protocol's order, never reaches the handler (<see cref="RelaySessionTracker"/>); anything
/// malformed ends the connection (then a reconnect).
/// </summary>
public sealed class RelayServerConnection : IAsyncDisposable
{
    private readonly RelayServerSettings _settings;
    private readonly Key _serverKey;
    private readonly IRelayServerSessions _sessions;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _send = new(1, 1);
    private readonly RelaySessionTracker _tracker;
    private readonly IRelayTunnelHandler? _tunnels;
    private IReadOnlySet<string> _announced = new HashSet<string>(StringComparer.Ordinal);
    private HashSet<string> _desired = new(StringComparer.Ordinal);
    private HashSet<string> _sent = new(StringComparer.Ordinal);
    private ClientWebSocket? _registered;
    private TimeSpan _registeredFor;
    private int _registrations;

    /// <summary>Creates the connection; <see cref="RunAsync"/> starts it.</summary>
    /// <param name="settings">The relay and the server.</param>
    /// <param name="serverKey">The server's Ed25519 identity key. It signs registrations only, and is never exported.</param>
    /// <param name="sessions">What the server does with sessions.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <param name="tunnels">
    /// What the server does with media relay tunnels (<c>TUNNEL.md</c>), or <c>null</c> to refuse every tunnel the relay announces.
    /// </param>
    public RelayServerConnection(RelayServerSettings settings, Key serverKey, IRelayServerSessions sessions, TimeProvider? timeProvider = null, IRelayTunnelHandler? tunnels = null)
    {
        _tunnels = tunnels;
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(serverKey);
        ArgumentNullException.ThrowIfNull(sessions);
        _settings = settings;
        _serverKey = serverKey;
        _sessions = sessions;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tracker = new RelaySessionTracker(_timeProvider);

        // Checks the key, the server ID and the relay ID now rather than at the first connect.
        _ = new RelayRegistrationSigner(serverKey, settings.ServerId, settings.RelayId, _timeProvider);
    }

    /// <summary>Gets whether the server is registered on the relay right now.</summary>
    public bool IsRegistered => Volatile.Read(ref _registered) is not null;

    /// <summary>Gets how many times the relay has welcomed the server since <see cref="RunAsync"/> started.</summary>
    public int Registrations => Volatile.Read(ref _registrations);

    /// <summary>Gets the capabilities the server uses on this relay since the last welcome.</summary>
    public IReadOnlySet<string> Capabilities { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Gets the code of the last error the relay sent or this side refused with, or <c>null</c>.</summary>
    public string? LastErrorCode { get; private set; }

    /// <summary>Keeps the registration until <paramref name="cancellationToken"/> is cancelled, reconnecting with backoff.</summary>
    /// <param name="cancellationToken">Token that ends the connection.</param>
    /// <returns>A task that completes when the token is cancelled.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var backoff = _settings.InitialBackoff;
        while (!cancellationToken.IsCancellationRequested)
        {
            _registeredFor = TimeSpan.Zero;
            try
            {
                await ConnectOnceAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (WebSocketException)
            {
                // The relay is unreachable or the connection broke: try again after the backoff.
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The handshake took too long.
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // Only a registration that lasted resets the backoff (audit A10 M2): a relay that welcomes the server and closes at
            // once, after asking for the most proof of work, must not keep the server's CPU busy at the fastest retry rate.
            if (_registeredFor >= _settings.KeepAliveTimeout)
            {
                backoff = _settings.InitialBackoff;
            }

            try
            {
                await Task.Delay(Jitter(backoff), _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, _settings.MaxBackoff.Ticks));
        }
    }

    /// <summary>
    /// Replaces the list of client keys allowed to ask for the server. The relay gets the difference now when registered,
    /// and the whole list after every reconnect.
    /// </summary>
    /// <param name="publicKeys">The clients' Ed25519 public keys, unpadded base64url; at most <see cref="RelayProtocol.MaxClientKeys"/>.</param>
    /// <param name="cancellationToken">Token to cancel the update.</param>
    /// <returns>A task that completes when the change is sent, or stored for the next connection.</returns>
    /// <exception cref="ArgumentException">Thrown when a key is not valid or there are too many.</exception>
    public async Task SetAllowedClientsAsync(IEnumerable<string> publicKeys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publicKeys);
        var desired = new HashSet<string>(publicKeys, StringComparer.Ordinal);
        if (desired.Count > RelayProtocol.MaxClientKeys
            || desired.Any(key => !RelayEncoding.TryDecodeExact(key, RelayRegistrationTranscript.PublicKeyBytes, out _)))
        {
            throw new ArgumentException("The client keys must be at most 1024 valid Ed25519 public keys.", nameof(publicKeys));
        }

        await _send.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _desired = desired;
            if (_registered is { } socket)
            {
                await SyncClientsAsync(socket, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (WebSocketException)
        {
            // The connection broke; the next one sends the whole list.
        }
        finally
        {
            _send.Release();
        }
    }

    /// <summary>Sends the answer to a client's offer, once per session.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns>
    /// <c>true</c> when sent; <c>false</c> when the server is not registered right now, or the session is not open here, has
    /// no offer, or is answered already.
    /// </returns>
    public Task<bool> SendAsync(SignalAnswer answer, CancellationToken cancellationToken) =>
        _tracker.TryAnswered(answer.Session) ? SendAsync(RelayMessageWriter.Write(answer), cancellationToken) : Task.FromResult(false);

    /// <summary>Sends more candidates to a client.</summary>
    /// <param name="candidates">The candidates.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns><c>true</c> when sent; <c>false</c> when the server is not registered right now.</returns>
    public Task<bool> SendAsync(SignalCandidates candidates, CancellationToken cancellationToken) => SendAsync(RelayMessageWriter.Write(candidates), cancellationToken);

    /// <summary>Ends a session.</summary>
    /// <param name="close">The session and the reason.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns><c>true</c> when sent; <c>false</c> when the server is not registered right now.</returns>
    public Task<bool> SendAsync(SessionClose close, CancellationToken cancellationToken)
    {
        _tracker.Close(close.Session);
        return SendAsync(RelayMessageWriter.Write(close), cancellationToken);
    }

    /// <summary>Declines a tunnel the relay announced (<c>TUNNEL.md</c> section 3.4).</summary>
    /// <param name="refuse">The tunnel.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns><c>true</c> when sent; <c>false</c> when the server is not registered right now.</returns>
    public Task<bool> SendAsync(TunnelRefuse refuse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refuse);
        return SendAsync(TunnelMessageWriter.Write(refuse), cancellationToken);
    }

    /// <summary>
    /// Joins a tunnel the relay announced, on a data connection of its own to the same relay (<c>TUNNEL.md</c> section 3.5),
    /// with the relay ID and the access secret of this connection's settings.
    /// </summary>
    /// <param name="open">The relay's announcement.</param>
    /// <param name="configureSocket">
    /// Further changes to the socket's options, after those of <see cref="RelayServerSettings.ConfigureSocket"/>, or <c>null</c>.
    /// </param>
    /// <param name="cancellationToken">Token to cancel the set-up.</param>
    /// <returns>The ready tunnel, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public Task<RelayOutcome<RelayTunnel>> JoinAsync(TunnelOpen open, Action<ClientWebSocketOptions>? configureSocket, CancellationToken cancellationToken)
    {
        var settings = _settings.ConfigureSocket;
        Action<ClientWebSocketOptions>? configure = settings is null ? configureSocket
            : configureSocket is null ? settings
            : options =>
            {
                settings(options);
                configureSocket(options);
            };
        return RelayTunnelJoiner.JoinAsync(TunnelProtocol.DataUri(_settings.RelayUri), _settings.RelayId, open, _settings.AccessSecret, configure, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _send.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<bool> SendAsync(byte[] message, CancellationToken cancellationToken)
    {
        await _send.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_registered is not { } socket)
            {
                return false;
            }

            await RelayWire.SendAsync(socket, message, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (WebSocketException)
        {
            return false;
        }
        finally
        {
            _send.Release();
        }
    }

    /// <summary>One connection: handshake, then messages until it ends. Leaves how long the server stayed registered in <c>_registeredFor</c>, however it ends.</summary>
    private async Task ConnectOnceAsync(CancellationToken cancellationToken)
    {
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol(RelayProtocol.SubProtocol);
        socket.Options.KeepAliveInterval = _settings.KeepAliveInterval;
        socket.Options.KeepAliveTimeout = _settings.KeepAliveTimeout;
        _settings.ConfigureSocket?.Invoke(socket.Options);
        using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            handshake.CancelAfter(_settings.HandshakeTimeout);
            await socket.ConnectAsync(_settings.RelayUri, handshake.Token).ConfigureAwait(false);
            if (!string.Equals(socket.SubProtocol, RelayProtocol.SubProtocol, StringComparison.Ordinal)
                || !await RegisterAsync(socket, handshake.Token).ConfigureAwait(false))
            {
                return;
            }
        }

        long registeredAt;
        await _send.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _sent = new(StringComparer.Ordinal);
            _tracker.Clear();
            await SyncClientsAsync(socket, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _registered, socket);
            Interlocked.Increment(ref _registrations);
            registeredAt = _timeProvider.GetTimestamp();
        }
        finally
        {
            _send.Release();
        }

        try
        {
            await ReceiveLoopAsync(socket, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await _send.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            Volatile.Write(ref _registered, null);
            _send.Release();
            _registeredFor = _timeProvider.GetElapsedTime(registeredAt);
        }
    }

    private async Task<bool> RegisterAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var signer = new RelayRegistrationSigner(_serverKey, _settings.ServerId, _settings.RelayId, _timeProvider, _settings.AccessSecret, _settings.Certificate?.Invoke());
        var (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
        if (message is null || !RelayMessageReader.TryReadHello(message, out var hello, out error) || !signer.TryAnswer(hello, out var answer, out error, cancellationToken))
        {
            return await RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        await RelayWire.SendAsync(socket, RelayMessageWriter.Write(answer), cancellationToken).ConfigureAwait(false);
        (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
        if (message is null)
        {
            return await RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        if (RelayMessageReader.TryReadError(message, out var refusal, out _))
        {
            // The relay refused (key_mismatch, limit_exceeded, …) and closes; the backoff decides when to try again.
            LastErrorCode = RelayErrorCodes.Normalize(refusal.Code);
            return false;
        }

        if (!RelayMessageReader.TryReadWelcome(message, out var welcome, out error)
            || !RelayCapabilities.TryRead(welcome.Capabilities, out var announced, out error))
        {
            return await RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        _announced = announced;
        Capabilities = RelayCapabilities.Select(announced, _settings.AllowedCapabilities);
        LastErrorCode = null;
        return true;
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        while (true)
        {
            var (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                if (error is not null)
                {
                    await RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
                    return;
                }

                // The relay closed (1001 when it restarts): answer the close, then the backoff starts at its first step.
                await AnswerCloseAsync(socket, cancellationToken).ConfigureAwait(false);
                return;
            }

            error = await DispatchAsync(message, cancellationToken).ConfigureAwait(false);
            if (ReferenceEquals(error, EndQuietly))
            {
                return;
            }

            if (error is not null)
            {
                await RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
                return;
            }
        }
    }

    /// <summary>Marks "the relay sent an error and closes": end the connection without answering.</summary>
    private static readonly RelayError EndQuietly = new(RelayErrorCodes.Malformed, "The relay ended the connection.");

    /// <summary>
    /// Hands one message to the session handler. Returns <c>null</c> to go on, <see cref="EndQuietly"/> after the relay's
    /// error, or the error to refuse with.
    /// </summary>
    private async Task<RelayError?> DispatchAsync(byte[] message, CancellationToken cancellationToken)
    {
        if (!RelayMessageParser.TryParse(message, out var envelope, out var error))
        {
            return error;
        }

        // A session whose lifetime is over is gone here even if the relay never says so.
        foreach (var expired in _tracker.TakeExpired())
        {
            await _sessions.OnSessionClosedAsync(new SessionClose(expired, SessionCloseReasons.Expired), cancellationToken).ConfigureAwait(false);
        }

        // The relay is not trusted (D-32): only sessions this side accepted, in the protocol's order and within its
        // limits, reach the handler. A message that does not fit is dropped, as the relay's own race rule does (PROTOCOL.md 9.5).
        switch (envelope.Type)
        {
            case RelayMessageTypes.SessionOpen when RelayMessageReader.TryReadSessionOpen(message, out var open, out error):
                if (!IsAllowed(open.ClientKey) || !_tracker.TryOpen(open.Session, open.ClientKey))
                {
                    // A key the server never allowed, a repeated ID, or too many sessions: closed at once, never handled.
                    await SendAsync(new SessionClose(open.Session, SessionCloseReasons.Closed), cancellationToken).ConfigureAwait(false);
                    return null;
                }

                await _sessions.OnSessionOpenAsync(open, cancellationToken).ConfigureAwait(false);
                return null;
            case RelayMessageTypes.SignalOffer when RelayMessageReader.TryReadOffer(message, out var offer, out error):
                if (_tracker.TryOffer(offer.Session))
                {
                    await _sessions.OnOfferAsync(offer, cancellationToken).ConfigureAwait(false);
                }

                return null;
            case RelayMessageTypes.SignalCandidates when RelayMessageReader.TryReadCandidates(message, out var candidates, out error):
                if (_tracker.TryCandidates(candidates.Session))
                {
                    await _sessions.OnCandidatesAsync(candidates, cancellationToken).ConfigureAwait(false);
                }

                return null;
            case RelayMessageTypes.PunchStart when RelayMessageReader.TryReadPunchStart(message, out var start, out error):
                if (_tracker.TryPunchStart(start.Session))
                {
                    await _sessions.OnPunchStartAsync(start, cancellationToken).ConfigureAwait(false);
                }

                return null;
            case RelayMessageTypes.SessionClose when RelayMessageReader.TryReadSessionClose(message, out var close, out error):
                if (_tracker.Close(close.Session))
                {
                    await _sessions.OnSessionClosedAsync(close, cancellationToken).ConfigureAwait(false);
                }

                return null;
            case TunnelMessageTypes.TunnelOpen when TunnelMessageReader.TryReadTunnelOpen(message, out var tunnel, out error):
                if (!_announced.Contains(RelayCapabilities.MediaRelay))
                {
                    // A relay that never offered the media relay sends a tunnel anyway: broken or hostile (TUNNEL.md 3.3).
                    return new(RelayErrorCodes.UnexpectedMessage, "The message type is not expected now.");
                }

                if (_tunnels is null || !Capabilities.Contains(RelayCapabilities.MediaRelay) || !IsAllowed(tunnel.ClientKey))
                {
                    // The owner did not allow the media relay here, or the key is not on the server's own list (TUNNEL.md 6.2).
                    await SendAsync(new TunnelRefuse(tunnel.Tunnel), cancellationToken).ConfigureAwait(false);
                    return null;
                }

                await _tunnels.OnTunnelOpenAsync(tunnel, cancellationToken).ConfigureAwait(false);
                return null;
            case RelayMessageTypes.Error when RelayMessageReader.TryReadError(message, out var refusal, out error):
                // The relay closes after an error (replaced, limit_exceeded, …); nothing to answer.
                LastErrorCode = RelayErrorCodes.Normalize(refusal.Code);
                return EndQuietly;
            case RelayMessageTypes.SessionOpen or RelayMessageTypes.SignalOffer or RelayMessageTypes.SignalCandidates
                or RelayMessageTypes.PunchStart or RelayMessageTypes.SessionClose or RelayMessageTypes.Error or TunnelMessageTypes.TunnelOpen:
                return error;
            default:
                return new(RelayErrorCodes.UnexpectedMessage, "The message type is not expected now.");
        }
    }

    private bool IsAllowed(string clientKey)
    {
        // The list changes under the send lock only; a reference read is enough here.
        var desired = Volatile.Read(ref _desired);
        return desired.Contains(clientKey);
    }

    /// <summary>Sends what the relay is missing of the allowed list: removals first, then additions, 32 keys per message.</summary>
    private async Task SyncClientsAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var remove = _sent.Where(key => !_desired.Contains(key)).ToArray();
        var add = _desired.Where(key => !_sent.Contains(key)).ToArray();
        foreach (var chunk in remove.Chunk(RelayProtocol.MaxClientKeysPerMessage))
        {
            await RelayWire.SendAsync(socket, RelayMessageWriter.Write(new ServerClients(Remove: chunk)), cancellationToken).ConfigureAwait(false);
            _sent.ExceptWith(chunk);
        }

        foreach (var chunk in add.Chunk(RelayProtocol.MaxClientKeysPerMessage))
        {
            await RelayWire.SendAsync(socket, RelayMessageWriter.Write(new ServerClients(Add: chunk)), cancellationToken).ConfigureAwait(false);
            _sent.UnionWith(chunk);
        }
    }

    private async Task<bool> RefuseAsync(ClientWebSocket socket, RelayError? error, CancellationToken cancellationToken)
    {
        if (error is not null)
        {
            LastErrorCode = error.Code;
            await RelayWire.RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private static async Task AnswerCloseAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException)
        {
            // The relay is gone already.
        }
    }

    /// <summary>Spreads reconnects of many servers after a relay restart: 80 % to 120 % of the backoff.</summary>
    private static TimeSpan Jitter(TimeSpan backoff) => backoff * (0.8 + (Random.Shared.NextDouble() * 0.4));
}
