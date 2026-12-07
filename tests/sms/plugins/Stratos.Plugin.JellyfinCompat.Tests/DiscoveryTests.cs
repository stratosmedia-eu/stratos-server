// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Discovery;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests the answer to Jellyfin clients' LAN discovery broadcasts (JFC-01.3).</summary>
public sealed class DiscoveryTests
{
    private static readonly Guid _serverId = Guid.Parse("0199c1a0-0000-7000-8000-000000000010");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies which datagrams count as the question.</summary>
    /// <param name="text">The datagram as text.</param>
    /// <param name="expected">Whether it is the question.</param>
    [Theory]
    [InlineData("who is JellyfinServer?", true)]
    [InlineData("Who is jellyfinserver?", true)]
    [InlineData("who is EmbyServer?", false)]
    [InlineData("", false)]
    public void IsQuestion_Datagram_IsRecognized(string text, bool expected)
    {
        DiscoveryProtocol.IsQuestion(Encoding.UTF8.GetBytes(text)).Should().Be(expected);
    }

    /// <summary>Verifies that an oversized datagram is not even decoded.</summary>
    [Fact]
    public void IsQuestion_OversizedDatagram_IsIgnored()
    {
        var datagram = Encoding.UTF8.GetBytes(DiscoveryProtocol.Question + new string(' ', DiscoveryProtocol.MaxQuestionLength));

        DiscoveryProtocol.IsQuestion(datagram).Should().BeFalse();
    }

    /// <summary>Verifies which senders are answered: local networks only.</summary>
    /// <param name="address">The sender's address.</param>
    /// <param name="expected">Whether it is on a local network.</param>
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("10.1.2.20", true)]
    [InlineData("169.254.10.10", true)]
    [InlineData("::ffff:192.168.1.5", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("192.169.1.1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("100.64.0.5", true)]
    [InlineData("100.127.255.254", true)]
    [InlineData("100.63.255.255", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("::1", true)]
    [InlineData("fe80::1c2d:3e4f", true)]
    [InlineData("fd7a:115c:a1e0::1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("fe00::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("2606:4700::1111", false)]
    public void IsLocalNetwork_Address_IsClassified(string address, bool expected)
    {
        DiscoveryProtocol.IsLocalNetwork(IPAddress.Parse(address)).Should().Be(expected);
    }

    /// <summary>Verifies that a question sent to the responder is answered with the published address, the server's identifier and its name.</summary>
    [Fact]
    public async Task Responder_Question_IsAnsweredWithTheServer()
    {
        // Arrange
        using var responder = CreateResponder(new JellyfinCompatOptions { PublishedUrl = "https://media.example.test/", Discovery = { Port = 0 } });
        await responder.StartAsync(Cancel);
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var target = new IPEndPoint(IPAddress.Loopback, responder.LocalEndPoint!.Port);

        // Act
        await client.SendAsync(Encoding.UTF8.GetBytes("not a question"), target, Cancel);
        await client.SendAsync(Encoding.UTF8.GetBytes(DiscoveryProtocol.Question), target, Cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var answer = await client.ReceiveAsync(timeout.Token);
        await responder.StopAsync(Cancel);

        // Assert: the only answer is the one to the question.
        Encoding.UTF8.GetString(answer.Buffer).Should().Be(
            "{\"Address\":\"https://media.example.test\",\"Id\":\"0199c1a0000070008000000000000010\",\"Name\":\"Home\"}");
        client.Available.Should().Be(0);
    }

    /// <summary>Verifies that a flood of questions gets a bounded number of answers per second.</summary>
    [Fact]
    public async Task Responder_FloodOfQuestions_AnswersAtMostTheLimit()
    {
        // Arrange
        using var responder = CreateResponder(new JellyfinCompatOptions { PublishedUrl = "https://media.example.test", Discovery = { Port = 0 } });
        await responder.StartAsync(Cancel);
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var target = new IPEndPoint(IPAddress.Loopback, responder.LocalEndPoint!.Port);
        var question = Encoding.UTF8.GetBytes(DiscoveryProtocol.Question);

        // Act
        for (var i = 0; i < DiscoveryResponder.MaxAnswersPerSecond * 3; i++)
        {
            await client.SendAsync(question, target, Cancel);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(400), Cancel);
        var answers = 0;
        while (client.Available > 0)
        {
            await client.ReceiveAsync(Cancel);
            answers++;
        }

        await responder.StopAsync(Cancel);

        // Assert: one window's worth, or two when the burst straddles a window boundary.
        answers.Should().BeInRange(1, DiscoveryResponder.MaxAnswersPerSecond * 2);
    }

    /// <summary>Verifies that, without a published address, a client is given this machine's address on its own network and the compat port.</summary>
    [Fact]
    public void GetAddressFor_NoPublishedUrl_UsesTheInterfaceTowardsTheClient()
    {
        // Act
        var address = DiscoveryResponder.GetAddressFor(new JellyfinCompatOptions { HttpPort = 9096 }, new IPEndPoint(IPAddress.Loopback, 40000));

        // Assert
        address.Should().Be("http://127.0.0.1:9096");
    }

    /// <summary>Verifies that an IPv6 client is given the server's IPv6 address in brackets.</summary>
    [Fact]
    public void GetAddressFor_IPv6Client_UsesBracketsAndNoZone()
    {
        // Arrange
        if (!Socket.OSSupportsIPv6 || !CanUseIPv6Loopback())
        {
            Assert.Skip("This machine has no IPv6 loopback.");
        }

        // Act
        var address = DiscoveryResponder.GetAddressFor(new JellyfinCompatOptions { HttpPort = 9096 }, new IPEndPoint(IPAddress.IPv6Loopback, 40000));

        // Assert
        address.Should().Be("http://[::1]:9096");
    }

    /// <summary>Verifies that the dual-mode socket still answers an IPv4 client, whose address arrives IPv4-mapped.</summary>
    [Fact]
    public void GetAddressFor_IPv4MappedClient_UsesTheIPv4Address()
    {
        // Act
        var address = DiscoveryResponder.GetAddressFor(new JellyfinCompatOptions { HttpPort = 9096 }, new IPEndPoint(IPAddress.Loopback.MapToIPv6(), 40000));

        // Assert
        address.Should().Be("http://127.0.0.1:9096");
    }

    /// <summary>Verifies that a question over IPv6 is answered when the machine has IPv6 (the responder listens on both families).</summary>
    [Fact]
    public async Task Responder_IPv6Question_IsAnswered()
    {
        // Arrange
        if (!Socket.OSSupportsIPv6 || !CanUseIPv6Loopback())
        {
            Assert.Skip("This machine has no IPv6 loopback.");
        }

        using var responder = CreateResponder(new JellyfinCompatOptions { PublishedUrl = "https://media.example.test", Discovery = { Port = 0 } });
        await responder.StartAsync(Cancel);
        using var client = new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, 0));
        var target = new IPEndPoint(IPAddress.IPv6Loopback, responder.LocalEndPoint!.Port);

        // Act
        await client.SendAsync(Encoding.UTF8.GetBytes(DiscoveryProtocol.Question), target, Cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var answer = await client.ReceiveAsync(timeout.Token);
        await responder.StopAsync(Cancel);

        // Assert
        Encoding.UTF8.GetString(answer.Buffer).Should().Contain("https://media.example.test");
    }

    /// <summary>Verifies that a taken port (a Jellyfin server on the same machine) and a switched-off responder leave the server running.</summary>
    [Fact]
    public async Task Responder_PortTakenOrDisabled_StaysOffWithoutFailing()
    {
        // Arrange
        using var other = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var takenPort = ((IPEndPoint)other.Client.LocalEndPoint!).Port;
        using var blocked = CreateResponder(new JellyfinCompatOptions { Discovery = { Port = takenPort } });
        using var disabled = CreateResponder(new JellyfinCompatOptions { Discovery = { Enabled = false, Port = 0 } });

        // Act
        await blocked.StartAsync(Cancel);
        await disabled.StartAsync(Cancel);
        await blocked.StopAsync(Cancel);
        await disabled.StopAsync(Cancel);

        // Assert
        blocked.LocalEndPoint.Should().BeNull();
        disabled.LocalEndPoint.Should().BeNull();
    }

    /// <summary>Verifies the answer document on its own.</summary>
    [Fact]
    public void CreateAnswer_Server_HasJellyfinsThreeFields()
    {
        // Act
        using var json = JsonDocument.Parse(DiscoveryProtocol.CreateAnswer("http://192.168.1.2:8096", _serverId, "Home"));

        // Assert
        json.RootElement.EnumerateObject().Select(property => property.Name).Should().Equal("Address", "Id", "Name");
    }

    private static DiscoveryResponder CreateResponder(JellyfinCompatOptions options)
    {
        var server = Substitute.For<IServerDescription>();
        server.Id.Returns(_serverId);
        server.Name.Returns("Home");
        return new DiscoveryResponder(Options.Create(options), server, NullLogger<DiscoveryResponder>.Instance);
    }

    private static bool CanUseIPv6Loopback()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(IPAddress.IPv6Loopback, 0));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
