// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Plugin.JellyfinCompat.Endpoints;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>The rule behind <c>/System/Endpoint</c> (JFC-03c): decided by the peer address alone, with discovery's definition of a local network.</summary>
public sealed class CompatExtrasEndpointsTests
{
    /// <summary>Verifies that loopback is local, private and link-local addresses are in the network, and public or missing ones are neither.</summary>
    /// <param name="address">The address of the peer, or <c>null</c> for a connection without one.</param>
    /// <param name="isLocal">Whether it is the server's own machine.</param>
    /// <param name="isInNetwork">Whether it is in a local network.</param>
    [Theory]
    [InlineData("127.0.0.1", true, true)]
    [InlineData("::1", true, true)]
    [InlineData("192.168.1.20", false, true)]
    [InlineData("10.0.0.5", false, true)]
    [InlineData("172.20.1.1", false, true)]
    [InlineData("169.254.3.4", false, true)]
    [InlineData("::ffff:192.168.1.20", false, true)]
    [InlineData("8.8.8.8", false, false)]
    [InlineData("172.32.0.1", false, false)]
    [InlineData("2001:db8::1", false, false)]
    [InlineData(null, false, false)]
    public void Describe_Address_FollowsTheDiscoveryRule(string? address, bool isLocal, bool isInNetwork)
    {
        // Act
        var info = CompatExtrasEndpoints.Describe(address is null ? null : IPAddress.Parse(address));

        // Assert
        info.IsLocal.Should().Be(isLocal);
        info.IsInNetwork.Should().Be(isInNetwork);
    }
}
