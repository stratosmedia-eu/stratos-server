// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>A session that came to the start signal through one relay of a failover list; the caller punches, then disposes it.</summary>
/// <param name="Relay">The relay that served it.</param>
/// <param name="Connection">The session's connection.</param>
/// <param name="Plan">The server's answer and the start signal.</param>
public sealed record RelayFailoverResult(RelayEndpoint Relay, RelayClientConnection Connection, RelayPunchPlan Plan) : IAsyncDisposable
{
    /// <summary>Ends the session and the connection.</summary>
    /// <returns>A task that completes when closed.</returns>
    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
