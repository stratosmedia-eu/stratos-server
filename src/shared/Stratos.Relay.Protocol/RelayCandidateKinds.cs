// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>The kinds of <see cref="RelayCandidate"/>. A kind never changes its meaning.</summary>
public static class RelayCandidateKinds
{
    /// <summary>An address of one of the peer's own network interfaces, with the port of its UDP socket.</summary>
    public const string Host = "host";

    /// <summary>The peer's reflexive address: what a STUN Binding answer reported for its UDP socket (its address outside the NAT).</summary>
    public const string ServerReflexive = "srflx";
}
