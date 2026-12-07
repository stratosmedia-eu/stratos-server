// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>
/// What a server does with the sessions a relay brings it (<see cref="RelayServerConnection"/>). Calls come one at a time,
/// in the order the relay sent them. Answer through <see cref="RelayServerConnection.SendAsync(SignalAnswer, CancellationToken)"/>.
/// </summary>
public interface IRelayServerSessions
{
    /// <summary>An allowed client asks for a session. The connection already checked the key against the server's own list.</summary>
    /// <param name="open">The session and the client's key.</param>
    /// <param name="cancellationToken">Token that ends with the connection.</param>
    /// <returns>A task that completes when handled.</returns>
    ValueTask OnSessionOpenAsync(SessionOpen open, CancellationToken cancellationToken);

    /// <summary>The client's offer: its candidates. Answer it to start hole punching.</summary>
    /// <param name="offer">The offer.</param>
    /// <param name="cancellationToken">Token that ends with the connection.</param>
    /// <returns>A task that completes when handled.</returns>
    ValueTask OnOfferAsync(SignalOffer offer, CancellationToken cancellationToken);

    /// <summary>More candidates from the client.</summary>
    /// <param name="candidates">The candidates.</param>
    /// <param name="cancellationToken">Token that ends with the connection.</param>
    /// <returns>A task that completes when handled.</returns>
    ValueTask OnCandidatesAsync(SignalCandidates candidates, CancellationToken cancellationToken);

    /// <summary>The relay says when to start punching.</summary>
    /// <param name="start">The session and the delay.</param>
    /// <param name="cancellationToken">Token that ends with the connection.</param>
    /// <returns>A task that completes when handled.</returns>
    ValueTask OnPunchStartAsync(PunchStart start, CancellationToken cancellationToken);

    /// <summary>The session ended (the client closed it, it expired, or the client went away).</summary>
    /// <param name="close">The session and the reason.</param>
    /// <param name="cancellationToken">Token that ends with the connection.</param>
    /// <returns>A task that completes when handled.</returns>
    ValueTask OnSessionClosedAsync(SessionClose close, CancellationToken cancellationToken);
}
