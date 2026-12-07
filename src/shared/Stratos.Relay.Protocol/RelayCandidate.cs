// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// One UDP address a peer can be reached at for hole punching (<see cref="SignalOffer"/>, <see cref="SignalAnswer"/>,
/// <see cref="SignalCandidates"/>). The relay checks the form and passes it on; it never sends anything to it.
/// </summary>
/// <param name="Kind">One of the <see cref="RelayCandidateKinds"/>.</param>
/// <param name="Address">An IPv4 or IPv6 address in its canonical text (as <see cref="IPAddress.ToString()"/> writes it), no zone.</param>
/// <param name="Port">The UDP port, 1 to 65535.</param>
public sealed record RelayCandidate(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("address"), JsonRequired] string Address,
    [property: JsonPropertyName("port"), JsonRequired] int Port)
{
    /// <summary>Creates a candidate from an endpoint.</summary>
    /// <param name="kind">One of the <see cref="RelayCandidateKinds"/>.</param>
    /// <param name="endPoint">The endpoint; an IPv4-mapped IPv6 address is written as IPv4.</param>
    /// <returns>The candidate.</returns>
    public static RelayCandidate From(string kind, IPEndPoint endPoint)
    {
        ArgumentNullException.ThrowIfNull(endPoint);
        var address = endPoint.Address.IsIPv4MappedToIPv6 ? endPoint.Address.MapToIPv4() : endPoint.Address;
        return new(kind, address.ToString(), endPoint.Port);
    }

    /// <summary>
    /// Checks the candidate: a known kind, a canonical unicast address (not unspecified, multicast or the IPv4 broadcast
    /// address, no zone, not IPv4-mapped), and a port from 1 to 65535.
    /// </summary>
    /// <param name="endPoint">The endpoint when the candidate is acceptable; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the candidate is acceptable.</returns>
    public bool TryGetEndPoint([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPEndPoint? endPoint)
    {
        endPoint = null;
        if (Kind is not (RelayCandidateKinds.Host or RelayCandidateKinds.ServerReflexive)
            || Port is < 1 or > IPEndPoint.MaxPort
            || Address is null || Address.Length > MaxAddressLength
            || !IPAddress.TryParse(Address, out var address)
            || !string.Equals(address.ToString(), Address, StringComparison.Ordinal)
            || address.IsIPv4MappedToIPv6
            || (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast)
            || IsMulticast(address))
        {
            return false;
        }

        endPoint = new(address, Port);
        return true;
    }

    /// <summary>The longest address text: a full IPv6 address.</summary>
    private const int MaxAddressLength = 39;

    private static bool IsMulticast(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetworkV6
            ? address.IsIPv6Multicast
            : (address.GetAddressBytes()[0] & 0xF0) == 0xE0;
}
