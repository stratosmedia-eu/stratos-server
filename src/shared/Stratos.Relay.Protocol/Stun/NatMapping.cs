// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Stun;

/// <summary>How the peer's NAT maps its UDP socket, as far as two relays can tell (<see cref="NatMappingCheck"/>).</summary>
public enum NatMapping
{
    /// <summary>One or both relays did not answer: nothing is known.</summary>
    Unknown,

    /// <summary>Both relays saw the same address and port: the mapping does not depend on the destination, so hole punching is likely to work.</summary>
    EndpointIndependent,

    /// <summary>The relays saw different ports or addresses (symmetric NAT): hole punching is unlikely to work, use the next path.</summary>
    EndpointDependent,
}
