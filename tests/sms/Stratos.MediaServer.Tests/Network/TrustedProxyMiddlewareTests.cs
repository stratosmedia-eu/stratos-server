// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Http;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.Tests.Network;

/// <summary>
/// Tests <see cref="TrustedProxyMiddleware"/> and <see cref="RequestOrigin"/> on single requests: whose headers
/// count, which hop is the client, and what counts as local.
/// </summary>
public sealed class TrustedProxyMiddlewareTests
{
    /// <summary>Verifies that forwarding headers from a peer that is not a trusted proxy change nothing, loopback included.</summary>
    /// <param name="peer">The connection's address.</param>
    /// <param name="trusted">The trusted proxies, comma-separated; empty for none.</param>
    [Theory]
    [InlineData("127.0.0.1", "")]
    [InlineData("::1", "")]
    [InlineData("192.168.1.50", "192.168.1.2")]
    [InlineData("198.51.100.4", "10.0.0.0/8")]
    public async Task Invoke_UntrustedPeerWithHeaders_IgnoresThem(string peer, string trusted)
    {
        // Arrange
        var context = Request(peer, ("X-Forwarded-For", "203.0.113.9"), ("X-Forwarded-Proto", "https"), ("X-Forwarded-Host", "evil.example"));

        // Act
        await RunAsync(context, Options(trusted));

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse(peer));
        context.Request.Scheme.Should().Be("http");
        context.Request.Host.Value.Should().Be("127.0.0.1:8790");
        context.Features.Get<ProxiedRequestFeature>().Should().BeNull();
        RequestOrigin.IsLocalMachine(context).Should().BeFalse();
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
    }

    /// <summary>Verifies that a trusted proxy's headers set the client's address, the scheme and the host.</summary>
    [Fact]
    public async Task Invoke_TrustedPeer_TakesClientSchemeAndHost()
    {
        // Arrange
        var context = Request("127.0.0.1", ("X-Forwarded-For", "203.0.113.9"), ("X-Forwarded-Proto", "HTTPS"), ("X-Forwarded-Host", "media.example.org"));

        // Act
        await RunAsync(context, Options("127.0.0.1"));

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.9"));
        context.Request.Scheme.Should().Be("https");
        context.Request.Host.Value.Should().Be("media.example.org");
        context.Features.Get<ProxiedRequestFeature>()!.ProxyAddress.Should().Be(IPAddress.Loopback);
        RequestOrigin.IsLocalMachine(context).Should().BeFalse();
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
    }

    /// <summary>
    /// Verifies the walk through the chain: trusted hops are skipped, the first untrusted one is the client, and
    /// whatever the client wrote further left never counts.
    /// </summary>
    /// <param name="chain">The <c>X-Forwarded-For</c> value.</param>
    /// <param name="expected">The client the server should see.</param>
    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("127.0.0.1, 203.0.113.9", "203.0.113.9")]
    [InlineData("198.51.100.1, 203.0.113.9, 172.18.0.5", "203.0.113.9")]
    [InlineData("203.0.113.9, 172.18.0.5", "203.0.113.9")]
    [InlineData("172.18.0.7, 172.18.0.5", "172.18.0.7")]
    [InlineData("203.0.113.9, unknown", "172.18.0.2")]
    [InlineData("unknown, 172.18.0.5", "172.18.0.2")]
    [InlineData("::ffff:192.168.1.30", "192.168.1.30")]
    public async Task Invoke_ChainOfHops_FindsTheNearestUntrustedHop(string chain, string expected)
    {
        // Arrange
        var context = Request("172.18.0.2", ("X-Forwarded-For", chain));

        // Act
        await RunAsync(context, Options("172.18.0.0/16"));

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse(expected));
    }

    /// <summary>
    /// Verifies that only the configured header kind counts: a client could add the other one, and a proxy
    /// passes on what it does not set itself.
    /// </summary>
    /// <param name="standard">Whether the configured kind is <c>Forwarded</c> (otherwise <c>X-Forwarded-*</c>).</param>
    /// <param name="expected">The client the server should see.</param>
    [Theory]
    [InlineData(false, "203.0.113.9")]
    [InlineData(true, "198.51.100.77")]
    public async Task Invoke_BothHeaderKinds_ReadsOnlyTheConfiguredOne(bool standard, string expected)
    {
        // Arrange
        var context = Request("10.0.0.2", ("X-Forwarded-For", "203.0.113.9"), ("Forwarded", "for=198.51.100.77;proto=https;host=media.example.org"));
        var options = Options("10.0.0.2");
        options.ForwardedHeader = standard ? ForwardedHeader.Forwarded : ForwardedHeader.XForwarded;

        // Act
        await RunAsync(context, options);

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse(expected));
        context.Request.Scheme.Should().Be(standard ? "https" : "http");
    }

    /// <summary>Verifies that a scheme other than http or https, and a host with anything but a name and a port, are ignored.</summary>
    /// <param name="proto">The <c>X-Forwarded-Proto</c> value.</param>
    /// <param name="host">The <c>X-Forwarded-Host</c> value.</param>
    [Theory]
    [InlineData("javascript", "user@media.example.org")]
    [InlineData("ftp", "media.example.org/path")]
    [InlineData("wss", "media example.org")]
    [InlineData("", "media.example.org:99999")]
    public async Task Invoke_InvalidProtoOrHost_KeepsTheOriginal(string proto, string host)
    {
        // Arrange
        var context = Request("127.0.0.1", ("X-Forwarded-For", "203.0.113.9"), ("X-Forwarded-Proto", proto), ("X-Forwarded-Host", host));

        // Act
        await RunAsync(context, Options("127.0.0.1"));

        // Assert
        context.Request.Scheme.Should().Be("http");
        context.Request.Host.Value.Should().Be("127.0.0.1:8790");
    }

    /// <summary>
    /// Verifies the first-run setup's case (GAPS #43): a trusted proxy on loopback that sends no header is not the
    /// server's own machine, and its caller is not on the home network either, because nobody knows who it is.
    /// </summary>
    [Fact]
    public async Task Invoke_TrustedLoopbackProxyWithoutHeaders_IsNeitherLocalMachineNorHomeNetwork()
    {
        // Arrange
        var context = Request("127.0.0.1");

        // Act
        await RunAsync(context, Options("127.0.0.1"));

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Loopback);
        context.Features.Get<ProxiedRequestFeature>()!.ClientFound.Should().BeFalse();
        RequestOrigin.IsLocalMachine(context).Should().BeFalse();
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
    }

    /// <summary>Verifies the classification without a proxy and behind a trusted one.</summary>
    /// <param name="peer">The connection's address.</param>
    /// <param name="forwardedFor">The client a trusted proxy names, or <c>null</c> for a direct connection.</param>
    /// <param name="localMachine">Whether the caller is the server's own machine.</param>
    /// <param name="localNetwork">Whether the caller is on the home network.</param>
    [Theory]
    [InlineData("127.0.0.1", null, true, true)]
    [InlineData("::ffff:127.0.0.1", null, true, true)]
    [InlineData("192.168.1.30", null, false, true)]
    [InlineData("100.101.102.103", null, false, true)]
    [InlineData("fd12:3456::1", null, false, true)]
    [InlineData("fe80::1", null, false, true)]
    [InlineData("203.0.113.9", null, false, false)]
    [InlineData("2001:db8::1", null, false, false)]
    [InlineData("10.0.0.2", "192.168.1.30", false, true)]
    [InlineData("10.0.0.2", "203.0.113.9", false, false)]
    [InlineData("10.0.0.2", "127.0.0.1", false, true)]
    public async Task RequestOrigin_Caller_IsClassified(string peer, string? forwardedFor, bool localMachine, bool localNetwork)
    {
        // Arrange
        var context = forwardedFor is null ? Request(peer) : Request(peer, ("X-Forwarded-For", forwardedFor));

        // Act
        await RunAsync(context, Options("10.0.0.2"));

        // Assert
        RequestOrigin.IsLocalMachine(context).Should().Be(localMachine);
        RequestOrigin.IsLocalNetwork(context).Should().Be(localNetwork);
    }

    /// <summary>
    /// Verifies that a broken <c>Forwarded</c> prefix from the client (SEC-R5, M1) does not drop the hops a trusted proxy
    /// appended to the same line: the client is still found, with its own address and the proxy's proto, and does not get
    /// the proxy's address (another rate-limit window) instead.
    /// </summary>
    /// <param name="line">The header line as the proxies pass it on.</param>
    /// <param name="trusted">The trusted proxies.</param>
    [Theory]
    [InlineData("x=\", for=198.51.100.77;proto=https", "10.0.0.2")]
    [InlineData("x=\"a\"b, for=198.51.100.77;proto=https", "10.0.0.2")]
    [InlineData("x=\", for=203.0.113.66, for=198.51.100.77;proto=https", "10.0.0.2")]
    [InlineData("x=\", for=198.51.100.77, for=10.0.0.3;proto=https", "10.0.0.2,10.0.0.3")]
    public async Task Invoke_BrokenForwardedPrefix_KeepsTheHopsTheProxyAppended(string line, string trusted)
    {
        // Arrange
        var context = Request("10.0.0.2", ("Forwarded", line));
        var options = Options(trusted);
        options.ForwardedHeader = ForwardedHeader.Forwarded;

        // Act
        await RunAsync(context, options);
        var origin = RequestOrigin.Describe(context);

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("198.51.100.77"));
        context.Features.Get<ProxiedRequestFeature>()!.ClientFound.Should().BeTrue();
        context.Request.Scheme.Should().Be("https");
        origin.Address.Should().Be("198.51.100.77");
        origin.IsLocalNetwork.Should().BeFalse();
    }

    private static DefaultHttpContext Request(string peer, params (string Name, string Value)[] headers)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Connection.RemotePort = 50123;
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("127.0.0.1:8790");
        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        return context;
    }

    private static NetworkOptions Options(string trusted) =>
        new() { TrustedProxies = trusted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) };

    private static Task RunAsync(HttpContext context, NetworkOptions options) =>
        new TrustedProxyMiddleware(_ => Task.CompletedTask, Microsoft.Extensions.Options.Options.Create(options)).InvokeAsync(context);
}
