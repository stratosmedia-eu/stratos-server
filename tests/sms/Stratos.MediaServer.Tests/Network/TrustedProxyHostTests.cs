// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Network;

/// <summary>
/// Tests trusted proxies through the real host (NET1-01). The test client plays the reverse proxy: it connects
/// from 127.0.0.1 and writes the forwarding headers a proxy would write.
/// </summary>
public sealed class TrustedProxyHostTests
{
    private const string LimitedPath = "/test/limited";
    private const string TrustLoopback = "--Stratos:Network:TrustedProxies:0=127.0.0.1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the sign-in limit behind a trusted proxy (GAPS #41): each real client has its own limit, so one
    /// client over the limit does not lock out the others.
    /// </summary>
    [Fact]
    public async Task RateLimit_BehindTrustedProxy_CountsEachClientApart()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=2", TrustLoopback);
        await using var running = await host.StartAsync(MapLimited, Cancel);

        // Act
        var first = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            first.Add((await SendAsync(running.Client, LimitedPath, ("X-Forwarded-For", "203.0.113.7"))).StatusCode);
        }

        var second = (await SendAsync(running.Client, LimitedPath, ("X-Forwarded-For", "203.0.113.8"))).StatusCode;

        // Assert
        first.Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests);
        second.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a client behind a trusted proxy cannot dodge the limit by writing its own addresses in front
    /// of the one the proxy appends.
    /// </summary>
    [Fact]
    public async Task RateLimit_ClientInventsHopsInFront_StillOneLimit()
    {
        // Arrange
        // The sign-in block (SEC-08.3) is off: after the first 429 it would answer the remote client 404, and this test is
        // about the partition of the limit.
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=2", TrustLoopback, "--Stratos:Security:Scanners:SignInBlockMinutes=0");
        await using var running = await host.StartAsync(MapLimited, Cancel);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await SendAsync(running.Client, LimitedPath, ("X-Forwarded-For", $"198.51.100.{i + 1}, 203.0.113.7"))).StatusCode);
        }

        // Assert
        statuses.Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// Verifies the first-run setup behind a trusted proxy on the same machine (GAPS #43): every caller at home needs
    /// the setup code. A proxy that names no client sends an unknown caller, which NET1-04 refuses altogether
    /// (<see cref="RemoteHardeningTests"/>).
    /// </summary>
    /// <param name="forwardedFor">The header the proxy sends.</param>
    [Theory]
    [InlineData("192.168.1.30")]
    [InlineData("10.0.0.5")]
    public async Task SetupStatus_ThroughTrustedLoopbackProxy_RequiresTheCode(string forwardedFor)
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // Act
        using var response = await SendAsync(running.Client, "/api/v1/setup/status", ("X-Forwarded-For", forwardedFor));
        var status = await response.Content.ReadFromJsonAsync<SetupStatusDto>(StratosJson.Options, Cancel);

        // Assert
        status!.CodeRequired.Should().BeTrue();
    }

    /// <summary>
    /// Verifies the Jellyfin-compatible port behind an HTTPS proxy (GAPS #45): <c>LocalAddress</c> carries the
    /// scheme and host the client called, and the same headers from an untrusted peer change nothing.
    /// </summary>
    /// <param name="trusted">Whether the loopback proxy is trusted.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompatPublicInfo_BehindHttpsProxy_ReportsTheClientsAddressOnlyWhenTrusted(bool trusted)
    {
        // Arrange
        var compatPort = GetFreePort();
        string[] args =
        [
            $"--urls=http://127.0.0.1:0;http://127.0.0.1:{compatPort}",
            $"--Plugins:jellyfin_compat:HttpPort={compatPort}",
            .. trusted ? new[] { TrustLoopback } : [],
        ];
        using var host = TestHost.Create(args);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var compat = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{compatPort}") };

        // Act
        using var response = await SendAsync(
            compat,
            "/System/Info/Public",
            ("X-Forwarded-For", "203.0.113.7"),
            ("X-Forwarded-Proto", "https"),
            ("X-Forwarded-Host", "jellyfin.example.org"));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

        // Assert
        json.RootElement.GetProperty("LocalAddress").GetString().Should().Be(trusted ? "https://jellyfin.example.org" : $"http://127.0.0.1:{compatPort}");
    }

    /// <summary>
    /// Verifies the addresses in <c>system/info</c>: the configured external ones always, the home-network ones
    /// not for a remote client behind the proxy.
    /// </summary>
    [Fact]
    public async Task SystemInfo_RemoteClientBehindProxy_GetsTheExternalUrlsOnly()
    {
        // Arrange
        using var host = TestHost.Create(
            "--urls=http://0.0.0.0:0",
            TrustLoopback,
            "--Stratos:Network:ExternalUrls:0=https://media.example.org/");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var client = LoopbackClient(running.App);

        // Act
        using var response = await SendAsync(client, "/api/v1/system/info", ("X-Forwarded-For", "203.0.113.7"));
        var info = await response.Content.ReadFromJsonAsync<ServerInfoDto>(StratosJson.Options, Cancel);

        // Assert
        info!.ExternalUrls.Should().Equal("https://media.example.org");
        info.LocalUrls.Should().BeNull();
    }

    /// <summary>
    /// Verifies that a caller on the home network gets the local addresses, built from the listening port and
    /// never pointing at loopback.
    /// </summary>
    [Fact]
    public async Task SystemInfo_HomeNetworkClient_GetsTheLocalUrls()
    {
        // Arrange
        using var host = TestHost.Create("--urls=http://0.0.0.0:0", TrustLoopback);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var port = new Uri(running.App.Urls.First()).Port;
        using var client = LoopbackClient(running.App);

        // Act
        using var response = await SendAsync(client, "/api/v1/system/info", ("X-Forwarded-For", "192.168.1.30"));
        var info = await response.Content.ReadFromJsonAsync<ServerInfoDto>(StratosJson.Options, Cancel);

        // Assert
        info!.ExternalUrls.Should().BeNull();
        (info.LocalUrls ?? []).Should().AllSatisfy(url =>
        {
            url.Should().StartWith("http://").And.EndWith($":{port}");
            url.Should().NotContain("127.0.0.1");
        });
    }

    /// <summary>Verifies that a proxy entry the server cannot use stops the build with its setting's name.</summary>
    /// <param name="setting">The bad setting.</param>
    [Theory]
    [InlineData("--Stratos:Network:TrustedProxies:0=caddy")]
    [InlineData("--Stratos:Network:TrustedProxies:0=10.0.0.1/8")]
    [InlineData("--Stratos:Network:ExternalUrls:0=ftp://media.example.org")]
    [InlineData("--Stratos:Network:ExternalUrls:0=https://user:pass@media.example.org")]
    public void Build_InvalidNetworkSetting_Fails(string setting)
    {
        // Arrange
        using var host = TestHost.Create(setting);

        // Act
        var act = () => host.Build();

        // Assert
        act.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain("Stratos:Network:");
    }

    private static void MapLimited(WebApplication app) =>
        app.MapGet(LimitedPath, () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Auth);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await client.SendAsync(request, Cancel);
    }

    /// <summary>A client for a host that listens on every interface: the wildcard address cannot be connected to.</summary>
    private static HttpClient LoopbackClient(WebApplication app) =>
        new() { BaseAddress = new Uri($"http://127.0.0.1:{new Uri(app.Urls.First()).Port}") };

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
