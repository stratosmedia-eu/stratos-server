// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>How a client works through a failover list (<see cref="RelayFailover"/>).</summary>
public sealed record RelayFailoverOptions
{
    /// <summary>The most relays a list may have.</summary>
    public const int MaxRelays = 8;

    /// <summary>Gets how long one relay has to connect, bring the server's answer and the start signal before the client moves on.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
