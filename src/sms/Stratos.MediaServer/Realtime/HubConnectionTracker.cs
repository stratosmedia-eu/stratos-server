// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Events;
using Stratos.MediaServer.Identity.Tokens;

namespace Stratos.MediaServer.Realtime;

/// <summary>
/// Knows the open hub connections by account, so that one can be ended when its account's access changes (GAPS #66). A
/// connection reads its groups once, at connect; ending it makes the client reconnect and get the groups of the new access.
/// </summary>
internal sealed class HubConnectionTracker
{
    private readonly ConcurrentDictionary<string, (Guid AccountId, HubCallerContext Context)> _connections = new();

    /// <summary>Starts tracking a connection. A token without a valid account claim is not tracked.</summary>
    /// <param name="context">The connection's context.</param>
    public void Add(HubCallerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Guid.TryParse(context.User?.FindFirstValue(StratosClaims.Subject), out var accountId))
        {
            _connections[context.ConnectionId] = (accountId, context);
        }
    }

    /// <summary>Stops tracking a connection.</summary>
    /// <param name="connectionId">The connection.</param>
    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    /// <summary>Ends every open connection of an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <returns>How many connections were ended.</returns>
    public int Abort(Guid accountId)
    {
        var ended = 0;
        foreach (var (connectionId, connection) in _connections)
        {
            if (connection.AccountId == accountId && _connections.TryRemove(connectionId, out _))
            {
                connection.Context.Abort();
                ended++;
            }
        }

        return ended;
    }
}

/// <summary>Ends the account's open hub connections when its access changes.</summary>
/// <param name="tracker">The open connections.</param>
internal sealed class AccountAccessChangedSubscriber(HubConnectionTracker tracker) : IEventSubscriber<AccountAccessChanged>
{
    /// <inheritdoc/>
    public Task HandleAsync(AccountAccessChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        tracker.Abort(domainEvent.AccountId);
        return Task.CompletedTask;
    }
}
