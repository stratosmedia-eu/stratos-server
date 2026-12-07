// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>One relay a client may try, as an entry of a failover list (<see cref="RelayFailover"/>).</summary>
/// <param name="RelayUri">The relay's endpoint, <c>wss://&lt;relay ID&gt;/relay</c> (plain <c>ws://</c> only in tests).</param>
/// <param name="RelayId">The relay ID the client signs for: the host name it dials and TLS verifies.</param>
public sealed record RelayEndpoint(Uri RelayUri, string RelayId)
{
    /// <summary>Gets the shared secret of a private relay, or <c>null</c> for a public one. The record prints the type name, never the secret.</summary>
    public RelayAccessSecret? AccessSecret { get; init; }
}
