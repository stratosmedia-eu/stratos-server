// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The client's failover over a list of relays (SMRS-05): the same server is registered on several relays (or on several nodes of
/// one cluster), and the client tries them in the order of the list until one brings it to the start signal. A relay that cannot be
/// reached, answers with an error, closes the session, or is too slow (<see cref="RelayFailoverOptions.AttemptTimeout"/>) counts as
/// failed, also when it fails half way (killed while the client waits for the answer): the next relay gets the whole attempt.
/// </summary>
public static class RelayFailover
{
    /// <summary>
    /// Connects through the first relay of the list that works and runs the signaling up to the start signal.
    /// </summary>
    /// <param name="relays">The relays in the order to try: 1 to <see cref="RelayFailoverOptions.MaxRelays"/>.</param>
    /// <param name="clientKey">The device's Ed25519 key. It signs the connect request only, and is never exported.</param>
    /// <param name="serverId">The server to ask for.</param>
    /// <param name="candidates">This client's candidates, at most <see cref="RelayProtocol.MaxCandidatesPerMessage"/>.</param>
    /// <param name="options">The failover settings, or <c>null</c> for the defaults.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <param name="cancellationToken">Token to cancel the whole attempt.</param>
    /// <returns>The first success, or the error of the last relay when every relay failed.</returns>
    /// <exception cref="ArgumentException">Thrown when the list is empty or longer than the limit.</exception>
    public static async Task<RelayOutcome<RelayFailoverResult>> ConnectAsync(
        IReadOnlyList<RelayEndpoint> relays,
        Key clientKey,
        Guid serverId,
        IReadOnlyList<RelayCandidate> candidates,
        RelayFailoverOptions? options,
        TimeProvider? timeProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relays);
        ArgumentNullException.ThrowIfNull(clientKey);
        ArgumentNullException.ThrowIfNull(candidates);
        if (relays.Count is 0 or > RelayFailoverOptions.MaxRelays)
        {
            throw new ArgumentException($"A failover list has 1 to {RelayFailoverOptions.MaxRelays} relays.", nameof(relays));
        }

        var settings = options ?? new RelayFailoverOptions();
        var clock = timeProvider ?? TimeProvider.System;
        RelayError last = new(RelayErrorCodes.NotAvailable, "No relay of the list could bring the server.");
        foreach (var relay in relays)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attempt = await TryAsync(relay, clientKey, serverId, candidates, settings.AttemptTimeout, clock, cancellationToken).ConfigureAwait(false);
            if (attempt.IsSuccess)
            {
                return attempt;
            }

            last = attempt.Error;
        }

        return new(null, last);
    }

    private static async Task<RelayOutcome<RelayFailoverResult>> TryAsync(
        RelayEndpoint relay,
        Key clientKey,
        Guid serverId,
        IReadOnlyList<RelayCandidate> candidates,
        TimeSpan timeout,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        RelayClientConnection? connection = null;
        try
        {
            var connected = await RelayClientConnection.ConnectAsync(relay.RelayUri, relay.RelayId, clientKey, serverId, clock, relay.AccessSecret, linked.Token).ConfigureAwait(false);
            if (!connected.IsSuccess)
            {
                return new(null, connected.Error);
            }

            connection = connected.Value;
            var offered = await connection.OfferAsync(candidates, linked.Token).ConfigureAwait(false);
            if (!offered.IsSuccess)
            {
                return new(null, offered.Error);
            }

            var result = new RelayFailoverResult(relay, connection, offered.Value);
            connection = null;
            return new(result, null);
        }
        catch (WebSocketException)
        {
            return new(null, new(SessionCloseReasons.Gone, "The relay could not be reached or the connection broke."));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(null, new(RelayErrorCodes.NotAvailable, "The relay did not answer in time."));
        }
        finally
        {
            if (connection is not null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
