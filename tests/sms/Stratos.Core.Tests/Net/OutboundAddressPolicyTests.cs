// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Core.Net;

namespace Stratos.Core.Tests.Net;

/// <summary>Tests for <see cref="OutboundAddressPolicy"/>.</summary>
public sealed class OutboundAddressPolicyTests
{
    /// <summary>
    /// Verifies the verdict of both policies for every range, its boundaries, and the IPv6 forms that carry an IPv4 address.
    /// </summary>
    /// <param name="address">The address in text form.</param>
    /// <param name="allowedInPublic">Whether <see cref="OutboundAddressPolicy.Public"/> allows it.</param>
    /// <param name="allowedWithPrivate">Whether <see cref="OutboundAddressPolicy.PrivateNetworksAllowed"/> allows it.</param>
    [Theory]
    // This host and the start of the space.
    [InlineData("0.0.0.0", false, false)]
    [InlineData("0.255.255.255", false, false)]
    [InlineData("1.0.0.0", true, true)]
    // RFC 1918.
    [InlineData("9.255.255.255", true, true)]
    [InlineData("10.0.0.0", false, true)]
    [InlineData("10.255.255.255", false, true)]
    [InlineData("11.0.0.0", true, true)]
    [InlineData("172.15.255.255", true, true)]
    [InlineData("172.16.0.0", false, true)]
    [InlineData("172.31.255.255", false, true)]
    [InlineData("172.32.0.0", true, true)]
    [InlineData("192.167.255.255", true, true)]
    [InlineData("192.168.0.0", false, true)]
    [InlineData("192.168.255.255", false, true)]
    [InlineData("192.169.0.0", true, true)]
    // CGNAT (Tailscale).
    [InlineData("100.63.255.255", true, true)]
    [InlineData("100.64.0.0", false, false)]
    [InlineData("100.127.255.255", false, false)]
    [InlineData("100.128.0.0", true, true)]
    // Loopback.
    [InlineData("126.255.255.255", true, true)]
    [InlineData("127.0.0.1", false, false)]
    [InlineData("127.255.255.255", false, false)]
    // Link-local, with the cloud metadata address.
    [InlineData("169.253.255.255", true, true)]
    [InlineData("169.254.0.0", false, false)]
    [InlineData("169.254.169.254", false, false)]
    [InlineData("169.254.255.255", false, false)]
    [InlineData("169.255.0.0", true, true)]
    // Protocol assignments, documentation, benchmarking, 6to4 relay.
    [InlineData("192.0.0.0", false, false)]
    [InlineData("192.0.0.255", false, false)]
    [InlineData("192.0.1.0", true, true)]
    [InlineData("192.0.2.1", false, false)]
    [InlineData("192.0.3.0", true, true)]
    [InlineData("192.88.99.1", false, false)]
    [InlineData("198.17.255.255", true, true)]
    [InlineData("198.18.0.0", false, false)]
    [InlineData("198.19.255.255", false, false)]
    [InlineData("198.20.0.0", true, true)]
    [InlineData("198.51.100.7", false, false)]
    [InlineData("203.0.113.9", false, false)]
    // Multicast, reserved, broadcast.
    [InlineData("223.255.255.255", true, true)]
    [InlineData("224.0.0.1", false, false)]
    [InlineData("239.255.255.255", false, false)]
    [InlineData("240.0.0.1", false, false)]
    [InlineData("255.255.255.255", false, false)]
    // Ordinary public addresses.
    [InlineData("1.1.1.1", true, true)]
    [InlineData("8.8.8.8", true, true)]
    [InlineData("93.184.216.34", true, true)]
    // IPv6: unspecified, loopback, global, documentation, Teredo, outside 2000::/3.
    [InlineData("::", false, false)]
    [InlineData("::1", false, false)]
    [InlineData("::808:808", false, false)]
    [InlineData("2000::1", true, true)]
    [InlineData("2606:4700:4700::1111", true, true)]
    [InlineData("2001:4860:4860::8888", true, true)]
    [InlineData("2001:db8::1", false, false)]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2", false, false)]
    [InlineData("3fff::1", false, false)]
    [InlineData("1::1", false, false)]
    [InlineData("4000::1", false, false)]
    // IPv6: link-local, site-local, ULA, multicast.
    [InlineData("fe80::1", false, false)]
    [InlineData("febf:ffff::1", false, false)]
    [InlineData("fec0::1", false, false)]
    [InlineData("fbff::1", false, false)]
    [InlineData("fc00::1", false, true)]
    [InlineData("fdff:ffff::1", false, true)]
    // The cloud metadata service inside the ULA range is never allowed; its neighbour is (second read SEC-R3, L4).
    [InlineData("fd00:ec2::254", false, false)]
    [InlineData("fd00:ec2::253", false, true)]
    [InlineData("fe00::1", false, false)]
    [InlineData("ff00::1", false, false)]
    [InlineData("ff02::1", false, false)]
    // IPv4-mapped: judged by the embedded address.
    [InlineData("::ffff:127.0.0.1", false, false)]
    [InlineData("::ffff:169.254.169.254", false, false)]
    [InlineData("::ffff:100.64.0.1", false, false)]
    [InlineData("::ffff:10.0.0.1", false, true)]
    [InlineData("::ffff:192.168.1.1", false, true)]
    [InlineData("::ffff:8.8.8.8", true, true)]
    // NAT64 64:ff9b::/96: judged by the embedded address; the local-use block is refused.
    [InlineData("64:ff9b::7f00:1", false, false)]
    [InlineData("64:ff9b::a9fe:a9fe", false, false)]
    [InlineData("64:ff9b::a00:1", false, true)]
    [InlineData("64:ff9b::808:808", true, true)]
    [InlineData("64:ff9b:1::808:808", false, false)]
    // 6to4 2002::/16: judged by the embedded address.
    [InlineData("2002:7f00:1::", false, false)]
    [InlineData("2002:a9fe:a9fe::1", false, false)]
    [InlineData("2002:a00:1::1", false, true)]
    [InlineData("2002:808:808::1", true, true)]
    public void IsAllowed_Address_MatchesTheRangeTable(string address, bool allowedInPublic, bool allowedWithPrivate)
    {
        // Arrange
        var ip = IPAddress.Parse(address);

        // Act
        var inPublic = OutboundAddressPolicy.Public.IsAllowed(ip);
        var withPrivate = OutboundAddressPolicy.PrivateNetworksAllowed.IsAllowed(ip);

        // Assert
        inPublic.Should().Be(allowedInPublic, "Public mode, {0}", address);
        withPrivate.Should().Be(allowedWithPrivate, "PrivateNetworksAllowed mode, {0}", address);
    }

    /// <summary>Verifies that no address is allowed in a way that makes loopback reachable in either mode.</summary>
    [Fact]
    public void IsAllowed_Loopback_IsRefusedInBothModes()
    {
        // Arrange
        var loopbacks = new[] { IPAddress.Loopback, IPAddress.IPv6Loopback, IPAddress.Parse("127.1.2.3") };

        // Act / Assert
        foreach (var address in loopbacks)
        {
            OutboundAddressPolicy.Public.IsAllowed(address).Should().BeFalse();
            OutboundAddressPolicy.PrivateNetworksAllowed.IsAllowed(address).Should().BeFalse();
        }
    }

    /// <summary>Verifies that a missing address is a programmer error.</summary>
    [Fact]
    public void IsAllowed_Null_Throws()
    {
        // Act
        var act = () => OutboundAddressPolicy.Public.IsAllowed(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }
}
