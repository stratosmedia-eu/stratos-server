// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>
/// The baseline NAT check (SMRS-02.5a): Binding requests to two relays at once, from the same socket, and a comparison of
/// the reflexive addresses they report. The same address and port means an endpoint-independent mapping (hole punching
/// likely); anything else is endpoint-dependent (symmetric NAT: skip to the next path). Works with any two relays that
/// answer STUN on different IP addresses; the filtering test needs paired relays (02.5b).
/// </summary>
/// <param name="client">The STUN client over the socket the peer will punch with.</param>
public sealed class NatMappingCheck(StunClient client)
{
    private readonly StunClient _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>Runs the check.</summary>
    /// <param name="first">The first relay's STUN endpoint.</param>
    /// <param name="second">The second relay's STUN endpoint, on another IP address.</param>
    /// <param name="cancellationToken">Token to cancel the check.</param>
    /// <returns>The verdict and what each relay saw.</returns>
    /// <exception cref="ArgumentException">Thrown when both endpoints have the same IP address: that tells nothing about the mapping.</exception>
    public async Task<NatMappingResult> RunAsync(IPEndPoint first, IPEndPoint second, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (Normalize(first.Address).Equals(Normalize(second.Address)))
        {
            throw new ArgumentException("The two relays must have different IP addresses.", nameof(second));
        }

        var queries = new[] { _client.QueryAsync(first, cancellationToken), _client.QueryAsync(second, cancellationToken) };
        var mapped = await Task.WhenAll(queries).ConfigureAwait(false);
        var verdict = mapped[0] is null || mapped[1] is null
            ? NatMapping.Unknown
            : mapped[0]!.Equals(mapped[1]) ? NatMapping.EndpointIndependent : NatMapping.EndpointDependent;
        return new(verdict, mapped[0], mapped[1]);
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
