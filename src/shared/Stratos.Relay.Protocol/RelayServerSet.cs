// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// A server's registrations on several relays at once (SMRS-05): one <see cref="RelayServerConnection"/> per relay, each with its own
/// reconnect and backoff, all for the same server ID and key. One relay going down never touches the others; clients with a
/// failover list (<see cref="RelayFailover"/>) reach the server through whichever relay is up. The relays may be nodes of one cluster
/// or independent relays; which, the server does not need to know.
/// </summary>
public sealed class RelayServerSet : IAsyncDisposable
{
    private readonly RelayServerConnection[] _connections;
    private readonly RelayServerSettings[] _settings;

    /// <summary>Creates the set; <see cref="RunAsync"/> starts it.</summary>
    /// <param name="relays">The relays, 1 to <see cref="RelayFailoverOptions.MaxRelays"/>, all for the same server ID, each relay once.</param>
    /// <param name="serverKey">The server's Ed25519 identity key. It signs registrations only, and is never exported.</param>
    /// <param name="sessionsFor">Creates the session handler of the relay at an index of <paramref name="relays"/>; each relay has its own sessions and session IDs.</param>
    /// <param name="timeProvider">The clock; <c>null</c> means the system clock.</param>
    /// <exception cref="ArgumentException">Thrown when the list is empty, too long, mixes server IDs or repeats a relay.</exception>
    public RelayServerSet(IReadOnlyList<RelayServerSettings> relays, Key serverKey, Func<int, IRelayServerSessions> sessionsFor, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(relays);
        ArgumentNullException.ThrowIfNull(serverKey);
        ArgumentNullException.ThrowIfNull(sessionsFor);
        if (relays.Count is 0 or > RelayFailoverOptions.MaxRelays)
        {
            throw new ArgumentException($"A server registers on 1 to {RelayFailoverOptions.MaxRelays} relays.", nameof(relays));
        }

        if (relays.Any(relay => relay.ServerId != relays[0].ServerId)
            || relays.Select(relay => relay.RelayId).Distinct(StringComparer.Ordinal).Count() != relays.Count)
        {
            throw new ArgumentException("Every relay of the set is for the same server ID, and each relay appears once.", nameof(relays));
        }

        _settings = [.. relays];
        _connections = [.. relays.Select((relay, index) => new RelayServerConnection(relay, serverKey, sessionsFor(index), timeProvider))];
    }

    /// <summary>Gets the connections, in the order of the relays given; a session handler answers through its own relay's connection.</summary>
    public IReadOnlyList<RelayServerConnection> Connections => _connections;

    /// <summary>Gets how many relays the server is registered on right now.</summary>
    public int RegisteredCount => _connections.Count(connection => connection.IsRegistered);

    /// <summary>
    /// Gets where each relay stands: a relay the server could not register on is reported with the code of its last error, never
    /// hidden behind the ones that worked.
    /// </summary>
    /// <returns>One entry per relay.</returns>
    public IReadOnlyList<RelayRegistrationStatus> GetStatus() =>
        [.. _connections.Select((connection, index) => new RelayRegistrationStatus(_settings[index].RelayId, connection.IsRegistered, connection.LastErrorCode))];

    /// <summary>Keeps the registrations until <paramref name="cancellationToken"/> is cancelled, each reconnecting by itself.</summary>
    /// <param name="cancellationToken">Token that ends the registrations.</param>
    /// <returns>A task that completes when the token is cancelled.</returns>
    public Task RunAsync(CancellationToken cancellationToken) => Task.WhenAll(_connections.Select(connection => connection.RunAsync(cancellationToken)));

    /// <summary>Replaces the allowed client keys on every relay (<see cref="RelayServerConnection.SetAllowedClientsAsync"/>).</summary>
    /// <param name="publicKeys">The clients' Ed25519 public keys, unpadded base64url.</param>
    /// <param name="cancellationToken">Token to cancel the update.</param>
    /// <returns>A task that completes when every relay has the change, or it is kept for its next connection.</returns>
    /// <exception cref="ArgumentException">Thrown when a key is not valid or there are too many.</exception>
    public async Task SetAllowedClientsAsync(IEnumerable<string> publicKeys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publicKeys);
        var keys = publicKeys.ToArray();
        foreach (var connection in _connections)
        {
            await connection.SetAllowedClientsAsync(keys, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Closes every connection.</summary>
    /// <returns>A task that completes when all are closed.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (var connection in _connections)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }
}
