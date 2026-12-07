// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// A client's session with one server through one relay (SMRS-02.1): connect and prove the device key, offer the
/// candidates, receive the server's answer and the start signal. One connection is one session; it ends with the session.
/// </summary>
public sealed class RelayClientConnection : IAsyncDisposable
{
    private readonly ClientWebSocket _socket;
    private bool _closed;

    private RelayClientConnection(ClientWebSocket socket, string session)
    {
        _socket = socket;
        Session = session;
    }

    /// <summary>Gets the session ID the relay gave this connection.</summary>
    public string Session { get; }

    /// <summary>
    /// Connects to a relay and asks for a server. The relay answers <see cref="RelayErrorCodes.NotAvailable"/> when the
    /// server is not registered there or does not allow this client's key; the two are not told apart.
    /// </summary>
    /// <param name="relayUri">The relay's endpoint, <c>wss://&lt;relay ID&gt;/relay</c> (plain <c>ws://</c> only in tests).</param>
    /// <param name="relayId">The relay ID the client signs for: the host name it dials and TLS verifies.</param>
    /// <param name="clientKey">The device's Ed25519 key. It signs the connect request only, and is never exported.</param>
    /// <param name="serverId">The server to ask for.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <param name="cancellationToken">Token to cancel the connect.</param>
    /// <returns>The connection, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public static Task<RelayOutcome<RelayClientConnection>> ConnectAsync(
        Uri relayUri,
        string relayId,
        Key clientKey,
        Guid serverId,
        TimeProvider? timeProvider,
        CancellationToken cancellationToken) =>
        ConnectAsync(relayUri, relayId, clientKey, serverId, timeProvider, accessSecret: null, cancellationToken);

    /// <summary>
    /// Connects to a relay and asks for a server, proving knowledge of a private relay's shared secret (SMRS-04). Otherwise
    /// the same as the overload without the secret.
    /// </summary>
    /// <param name="relayUri">The relay's endpoint, <c>wss://&lt;relay ID&gt;/relay</c> (plain <c>ws://</c> only in tests).</param>
    /// <param name="relayId">The relay ID the client signs for: the host name it dials and TLS verifies.</param>
    /// <param name="clientKey">The device's Ed25519 key. It signs the connect request only, and is never exported.</param>
    /// <param name="serverId">The server to ask for.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <param name="accessSecret">The relay's shared secret, or <c>null</c> for a public relay. Only a per-connection proof is sent.</param>
    /// <param name="cancellationToken">Token to cancel the connect.</param>
    /// <returns>The connection, or the refusal (<see cref="RelayErrorCodes.AccessRefused"/> for a missing or wrong secret).</returns>
    /// <exception cref="WebSocketException">Thrown when the relay cannot be reached.</exception>
    public static async Task<RelayOutcome<RelayClientConnection>> ConnectAsync(
        Uri relayUri,
        string relayId,
        Key clientKey,
        Guid serverId,
        TimeProvider? timeProvider,
        RelayAccessSecret? accessSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relayUri);
        var signer = new RelayConnectSigner(clientKey, relayId, timeProvider ?? TimeProvider.System, accessSecret);
        var socket = new ClientWebSocket();
        var handedOver = false;
        try
        {
            socket.Options.AddSubProtocol(RelayProtocol.SubProtocol);
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(RelayProtocol.KeepAliveIntervalSeconds);
            socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(RelayProtocol.KeepAliveTimeoutSeconds);
            await socket.ConnectAsync(relayUri, cancellationToken).ConfigureAwait(false);
            var (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            if (message is null || !RelayMessageReader.TryReadHello(message, out var hello, out error) || !signer.TryAnswer(hello, serverId, out var request, out error, cancellationToken))
            {
                return await FailAsync(socket, error, cancellationToken).ConfigureAwait(false);
            }

            await RelayWire.SendAsync(socket, RelayMessageWriter.Write(request), cancellationToken).ConfigureAwait(false);
            (message, error) = await RelayWire.ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            if (message is not null && RelayMessageReader.TryReadError(message, out var refusal, out _))
            {
                return new(null, RefusedByRelay(refusal));
            }

            if (message is null || !RelayMessageReader.TryReadConnected(message, out var connected, out error))
            {
                return await FailAsync(socket, error, cancellationToken).ConfigureAwait(false);
            }

            handedOver = true;
            return new(new RelayClientConnection(socket, connected.Session), null);
        }
        finally
        {
            if (!handedOver)
            {
                socket.Dispose();
            }
        }
    }

    /// <summary>
    /// Sends the offer and waits for the server's answer and the relay's start signal. A session the server or the relay
    /// closes instead comes back as an error with the close reason as its code.
    /// </summary>
    /// <param name="candidates">This client's candidates, at most <see cref="RelayProtocol.MaxCandidatesPerMessage"/>.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The plan, or the refusal.</returns>
    /// <exception cref="WebSocketException">Thrown when the connection breaks.</exception>
    public async Task<RelayOutcome<RelayPunchPlan>> OfferAsync(IReadOnlyList<RelayCandidate> candidates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        await RelayWire.SendAsync(_socket, RelayMessageWriter.Write(new SignalOffer(Session, candidates)), cancellationToken).ConfigureAwait(false);
        SignalAnswer? answer = null;
        while (true)
        {
            var (message, error) = await RelayWire.ReceiveAsync(_socket, cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                return await EndAsync(error ?? new(SessionCloseReasons.Gone, "The relay closed the connection."), cancellationToken).ConfigureAwait(false);
            }

            if (answer is null && RelayMessageReader.TryReadAnswer(message, out answer, out _) && answer.Session == Session)
            {
                continue;
            }

            if (answer is not null && RelayMessageReader.TryReadPunchStart(message, out var start, out _) && start.Session == Session)
            {
                return new(new(answer, start), null);
            }

            if (RelayMessageReader.TryReadSessionClose(message, out var close, out _) && close.Session == Session)
            {
                _closed = true;
                return new(null, new(close.Reason, "The session was closed."));
            }

            if (RelayMessageReader.TryReadError(message, out var refusal, out _))
            {
                _closed = true;
                return new(null, RefusedByRelay(refusal));
            }

            return await EndAsync(new(RelayErrorCodes.UnexpectedMessage, "The message type is not expected now."), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Ends the session (when still open) and the connection.</summary>
    /// <returns>A task that completes when closed.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_closed && _socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await RelayWire.SendAsync(_socket, RelayMessageWriter.Write(new SessionClose(Session, SessionCloseReasons.Closed)), timeout.Token).ConfigureAwait(false);
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (WebSocketException)
        {
            // The relay is gone already.
        }
        catch (OperationCanceledException)
        {
            // The relay did not take the close in time.
        }
        finally
        {
            _socket.Dispose();
        }
    }

    /// <summary>The refusal as the caller sees it: the code mapped to a known one, the relay's own text left out (D-32).</summary>
    private static RelayError RefusedByRelay(RelayErrorMessage refusal) => new(RelayErrorCodes.Normalize(refusal.Code), "The relay refused the request.");

    private async Task<RelayOutcome<RelayPunchPlan>> EndAsync(RelayError error, CancellationToken cancellationToken)
    {
        _closed = true;
        if (error.Code != SessionCloseReasons.Gone)
        {
            await RelayWire.RefuseAsync(_socket, error, cancellationToken).ConfigureAwait(false);
        }

        return new(null, error);
    }

    private static async Task<RelayOutcome<RelayClientConnection>> FailAsync(ClientWebSocket socket, RelayError? error, CancellationToken cancellationToken)
    {
        error ??= new(SessionCloseReasons.Gone, "The relay closed the connection.");
        if (error.Code != SessionCloseReasons.Gone)
        {
            await RelayWire.RefuseAsync(socket, error, cancellationToken).ConfigureAwait(false);
        }

        return new(null, error);
    }
}
