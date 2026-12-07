// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>
/// Sends STUN requests from one UDP socket and returns the answers. One socket matters: the mapping a NAT gives is per
/// local socket, so every request of a NAT check, and the hole punching after it, must leave from the same one.
/// </summary>
public interface IStunTransport
{
    /// <summary>
    /// Sends one request to a server and waits for a datagram from that server with the same transaction ID.
    /// </summary>
    /// <param name="server">The STUN server.</param>
    /// <param name="request">The request datagram.</param>
    /// <param name="timeout">How long to wait for the answer.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The answer's bytes, or <c>null</c> when none came in time.</returns>
    ValueTask<byte[]?> ExchangeAsync(IPEndPoint server, ReadOnlyMemory<byte> request, TimeSpan timeout, CancellationToken cancellationToken);
}
