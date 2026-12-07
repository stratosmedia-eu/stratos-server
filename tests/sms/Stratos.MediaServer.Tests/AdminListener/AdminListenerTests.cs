// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Stratos.MediaServer.AdminListener;

namespace Stratos.MediaServer.Tests.AdminListener;

/// <summary>
/// Tests the administration port (ADMNET-01a, DECISIONS.md D-37): administration routes answer only there and only
/// to callers on the home network; everything else gets 404.
/// </summary>
public sealed class AdminListenerTests
{
    private const string AdminPath = "/api/v1/test-admin";
    private const string TrustLoopback = "--Stratos:Network:TrustedProxies:0=127.0.0.1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an administration route on the media port does not exist (404).</summary>
    [Fact]
    public async Task AdminRoute_MediaPort_Returns404()
    {
        // Arrange
        await using var server = await AdminServer.StartAsync();

        // Act
        using var response = await server.Media.GetAsync(AdminPath, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that an administration route answers on the administration port from this machine.</summary>
    [Fact]
    public async Task AdminRoute_AdminPortFromLoopback_Returns200()
    {
        // Arrange
        await using var server = await AdminServer.StartAsync();

        // Act
        using var response = await server.Admin.GetAsync(AdminPath, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Cancel)).Should().Be("admin");
    }

    /// <summary>Verifies that a media route does not exist on the administration port.</summary>
    [Fact]
    public async Task MediaRoute_AdminPort_Returns404()
    {
        // Arrange
        await using var server = await AdminServer.StartAsync();

        // Act
        using var onMedia = await server.Media.GetAsync("/api/v1/system/info", Cancel);
        using var onAdmin = await server.Admin.GetAsync("/api/v1/system/info", Cancel);

        // Assert
        onMedia.StatusCode.Should().Be(HttpStatusCode.OK);
        onAdmin.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the home-network check behind a trusted proxy: a client on the home network gets the route; an internet
    /// client, a proxy that names no client, and by default a Tailscale/CGNAT client, over IPv4 or Tailscale's IPv6, get 404.
    /// </summary>
    /// <param name="forwardedFor">The client address the proxy reports, or empty for none.</param>
    /// <param name="expected">The status the administration port answers with.</param>
    [Theory]
    [InlineData("192.168.1.30", HttpStatusCode.OK)]
    [InlineData("100.101.102.103", HttpStatusCode.NotFound)]
    [InlineData("fd00::5", HttpStatusCode.OK)]
    [InlineData("fd7a:115c:a1e0::1234", HttpStatusCode.NotFound)]
    [InlineData("203.0.113.7", HttpStatusCode.NotFound)]
    [InlineData("2001:db8::7", HttpStatusCode.NotFound)]
    [InlineData("", HttpStatusCode.NotFound)]
    public async Task AdminRoute_ThroughTrustedProxy_FollowsTheClientsNetwork(string forwardedFor, HttpStatusCode expected)
    {
        // Arrange
        await using var server = await AdminServer.StartAsync(TrustLoopback);

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Get, AdminPath);
        if (forwardedFor.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        }

        using var response = await server.Admin.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(expected);
    }

    /// <summary>Verifies that <c>Stratos:Admin:TrustCgnatVpn</c> lets a Tailscale/CGNAT client in, directly behind the trusted proxy.</summary>
    [Fact]
    public async Task AdminRoute_TailscaleClientWithTrustCgnatVpn_Returns200()
    {
        // Arrange
        await using var server = await AdminServer.StartAsync(TrustLoopback, "--Stratos:Admin:TrustCgnatVpn=true");

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Get, AdminPath);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "100.101.102.103");
        using var response = await server.Admin.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a caller that sends forwarding headers without being a trusted proxy is not on the home network:
    /// every path on the administration port answers 404, also one no route has, with no challenge that would show
    /// an administration exists.
    /// </summary>
    /// <param name="path">The requested path.</param>
    [Theory]
    [InlineData(AdminPath)]
    [InlineData("/api/v1/system/info")]
    [InlineData("/admin/")]
    [InlineData("/nothing-here")]
    public async Task AnyPath_AdminPortUntrustedForwarding_Returns404(string path)
    {
        // Arrange
        await using var server = await AdminServer.StartAsync();

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "192.168.1.30");
        using var response = await server.Admin.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.WwwAuthenticate.Should().BeEmpty();
    }

    /// <summary>Verifies that the administration port cannot be the media port: the start-up stops with the setting's name.</summary>
    [Fact]
    public void Build_AdminPortSameAsMediaPort_FailsWithTheSettingsName()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:HttpPort=8790", "--Stratos:Admin:HttpPort=8790");

        // Act
        var act = () => host.Build();

        // Assert
        act.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().WithMessage("*Stratos:Admin:HttpPort*");
    }

    /// <summary>Verifies that an internet address or a wildcard is refused as an administration address.</summary>
    /// <param name="address">The configured address.</param>
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("203.0.113.7")]
    [InlineData("192.168.1.0/24")]
    [InlineData("server.local")]
    [InlineData("100.101.102.103")]
    public void Build_PublicOrWildcardBindAddress_FailsWithTheSettingsName(string address)
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:Admin:BindAddresses:0={address}");

        // Act
        var act = () => host.Build();

        // Assert
        act.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().WithMessage("*Stratos:Admin:BindAddresses*");
    }

    /// <summary>
    /// Verifies the default listening addresses: loopback and the home-network addresses of the interfaces, never an
    /// internet, link-local, or wildcard address, and a CGNAT address only with the switch.
    /// </summary>
    [Fact]
    public void GetUrls_Default_HomeNetworkAddressesOnly()
    {
        // Arrange
        IPAddress[] interfaces =
        [
            IPAddress.Parse("192.168.1.20"),
            IPAddress.Parse("203.0.113.7"),
            IPAddress.Parse("100.101.102.103"),
            IPAddress.Parse("169.254.10.10"),
            IPAddress.Parse("fe80::1"),
            IPAddress.Parse("fd12:3456::9"),
            IPAddress.Parse("fd7a:115c:a1e0::42"),
            IPAddress.Parse("2001:db8::7"),
            IPAddress.Loopback,
            IPAddress.Parse("::ffff:10.0.0.5"),
        ];

        // Act
        var urls = AdminListenerAddresses.GetUrls(8791, [], interfaces, trustCgnatVpn: false);
        var withCgnat = AdminListenerAddresses.GetUrls(8791, [], interfaces, trustCgnatVpn: true);

        // Assert
        urls.Should().Equal(
            "http://localhost:8791",
            "http://192.168.1.20:8791",
            "http://10.0.0.5:8791",
            "http://[fd12:3456::9]:8791");
        withCgnat.Should().Equal(
            "http://localhost:8791",
            "http://192.168.1.20:8791",
            "http://100.101.102.103:8791",
            "http://10.0.0.5:8791",
            "http://[fd12:3456::9]:8791",
            "http://[fd7a:115c:a1e0::42]:8791");
    }

    /// <summary>Verifies that configured addresses replace the default list.</summary>
    [Fact]
    public void GetUrls_Configured_UsesThoseAddresses()
    {
        // Act
        var urls = AdminListenerAddresses.GetUrls(9000, ["10.0.0.5", "127.0.0.1"], [IPAddress.Parse("192.168.1.20")], trustCgnatVpn: false);

        // Assert
        urls.Should().Equal("http://10.0.0.5:9000", "http://127.0.0.1:9000");
    }

    /// <summary>A server on two loopback ports: the media port and the administration port, with one test administration route.</summary>
    private sealed class AdminServer : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly RunningHost _running;

        private AdminServer(TestHost host, RunningHost running, int adminPort)
        {
            _host = host;
            _running = running;
            Admin = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{adminPort}") };

            // Not RunningHost's client: that one would send administration routes to the administration port by itself.
            Media = new HttpClient { BaseAddress = running.Client.BaseAddress };
        }

        public HttpClient Media { get; }

        public HttpClient Admin { get; }

        public static async Task<AdminServer> StartAsync(params string[] extraArgs)
        {
            var host = TestHost.Create(extraArgs);
            var running = await host.StartAsync(app => app.MapGet(AdminPath, () => Results.Text("admin")).OnAdminListener(), Cancel);
            var adminPort = new Uri(running.App.Urls.Last()).Port;
            return new AdminServer(host, running, adminPort);
        }

        public async ValueTask DisposeAsync()
        {
            Admin.Dispose();
            Media.Dispose();
            await _running.DisposeAsync();
            _host.Dispose();
        }
    }
}
