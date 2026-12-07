// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Configuration;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.Tests.Network;

/// <summary>Tests <see cref="LocalUrls.Build"/>: which listening addresses become home-network URLs.</summary>
public sealed class LocalUrlsTests
{
    private static readonly IPAddress[] _interfaces =
    [
        IPAddress.Parse("fd00::20"),
        IPAddress.Parse("192.168.1.20"),
        IPAddress.Parse("fe80::1"),
        IPAddress.Parse("203.0.113.5"),
        IPAddress.Parse("100.100.1.2"),
    ];

    /// <summary>
    /// Verifies that a wildcard address becomes every home-network address of the machine (IPv4 first), without
    /// public, link-local, or plugin ports.
    /// </summary>
    [Fact]
    public void Build_WildcardAddress_ListsTheHomeNetworkAddresses()
    {
        // Act
        var urls = LocalUrls.Build(["http://[::]:8790", "http://[::]:8096"], [8096], _interfaces);

        // Assert
        urls.Should().Equal("http://192.168.1.20:8790", "http://100.100.1.2:8790", "http://[fd00::20]:8790");
    }

    /// <summary>Verifies the other listening forms: IPv4 wildcard, one address, loopback, and a host name.</summary>
    /// <param name="listening">The listening address.</param>
    /// <param name="expected">The URLs, separated by spaces; empty for none.</param>
    [Theory]
    [InlineData("http://0.0.0.0:8790", "http://192.168.1.20:8790 http://100.100.1.2:8790")]
    [InlineData("https://192.168.1.20:8920", "https://192.168.1.20:8920")]
    [InlineData("http://127.0.0.1:8790", "")]
    [InlineData("http://localhost:8790", "")]
    [InlineData("http://203.0.113.5:8790", "")]
    public void Build_ListeningAddress_GivesTheseUrls(string listening, string expected)
    {
        // Act
        var urls = LocalUrls.Build([listening], [], _interfaces);

        // Assert
        urls.Should().Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Verifies which interface names are treated as virtual bridges and which as real networks.</summary>
    /// <param name="name">The interface name.</param>
    /// <param name="isVirtual">Whether the interface is virtual.</param>
    [Theory]
    [InlineData("docker0", true)]
    [InlineData("br-1a2b3c4d5e6f", true)]
    [InlineData("veth9f3c2a1", true)]
    [InlineData("virbr0", true)]
    [InlineData("vEthernet (WSL)", true)]
    [InlineData("vEthernet (Default Switch)", true)]
    [InlineData("VMware Network Adapter VMnet8", true)]
    [InlineData("eth0", false)]
    [InlineData("enp3s0", false)]
    [InlineData("wlan0", false)]
    [InlineData("br0", false)]
    [InlineData("vmbr0", false)]
    [InlineData("Ethernet", false)]
    [InlineData("vEthernet (External)", false)]
    [InlineData("Wi-Fi", false)]
    public void IsVirtualInterface_Name_ClassifiesBridges(string name, bool isVirtual) =>
        LocalUrls.IsVirtualInterface(name).Should().Be(isVirtual);

    /// <summary>
    /// Verifies that before the server listens, the configured addresses stand for the listening ones (AUTH-08.2):
    /// every <c>urls</c> entry and the <c>Url</c> of every Kestrel endpoint.
    /// </summary>
    [Fact]
    public void GetConfiguredAddresses_UrlsAndKestrelEndpoints_ReadsBoth()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["urls"] = "http://*:8790; http://127.0.0.1:8791",
            ["Kestrel:Endpoints:Media:Url"] = "http://0.0.0.0:8792",
        }).Build();

        // Act
        var addresses = LocalUrls.GetConfiguredAddresses(configuration);

        // Assert
        addresses.Should().Equal("http://*:8790", "http://127.0.0.1:8791", "http://0.0.0.0:8792");
    }
}
