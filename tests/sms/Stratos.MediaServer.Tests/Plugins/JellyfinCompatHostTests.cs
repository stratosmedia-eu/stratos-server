// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Tests the Jellyfin-compatible API as the server ships it (JFC-01): on a port of its own, apart from the
/// native API in both directions (DECISIONS.md D-04).
/// </summary>
public sealed class JellyfinCompatHostTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the compat port describes the server in Jellyfin's shape: PascalCase, the identifier without dashes, the imitated version.</summary>
    [Fact]
    public async Task GetPublicSystemInfo_CompatPort_AnswersInJellyfinsShape()
    {
        // Arrange
        await using var server = await CompatServer.StartAsync();
        var native = await server.Native.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", StratosJson.Options, Cancel);

        // Act
        using var response = await server.Compat.GetAsync(new Uri("/System/Info/Public", UriKind.Relative), Cancel);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = json.RootElement;
        info.GetProperty("Id").GetString().Should().Be(native!.Id.ToString("N"));
        info.GetProperty("ServerName").GetString().Should().Be(native.Name);
        info.GetProperty("Version").GetString().Should().Be("12.4.0");
        info.GetProperty("ProductName").GetString().Should().Be("Jellyfin Server");
        info.GetProperty("LocalAddress").GetString().Should().Be($"http://127.0.0.1:{server.CompatPort}");
        info.GetProperty("StartupWizardCompleted").GetBoolean().Should().BeTrue();
        info.GetProperty("OperatingSystem").GetString().Should().BeEmpty();
    }

    /// <summary>Verifies the other routes of the shell: ping, branding, and the system information that needs a login.</summary>
    [Fact]
    public async Task ShellRoutes_CompatPort_Answer()
    {
        // Arrange
        await using var server = await CompatServer.StartAsync();

        // Act
        var ping = await server.Compat.GetStringAsync(new Uri("/System/Ping", UriKind.Relative), Cancel);
        using var postPing = await server.Compat.PostAsync(new Uri("/System/Ping", UriKind.Relative), null, Cancel);
        var branding = await server.Compat.GetStringAsync(new Uri("/Branding/Configuration", UriKind.Relative), Cancel);
        using var systemInfo = await server.Compat.GetAsync(new Uri("/System/Info", UriKind.Relative), Cancel);

        // Assert
        ping.Should().Be("\"Jellyfin Server\"");
        postPing.StatusCode.Should().Be(HttpStatusCode.OK);
        branding.Should().Be("{\"SplashscreenEnabled\":false}");
        systemInfo.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the two login-page routes that need no login. Routing ignores letter case, and the Tizen app asks for <c>/users/public</c>.</summary>
    /// <param name="path">The route as a client spells it.</param>
    /// <param name="expected">The JSON body it gets.</param>
    [Theory]
    [InlineData("/QuickConnect/Enabled", "false")]
    [InlineData("/Users/Public", "[]")]
    [InlineData("/users/public", "[]")]
    public async Task LoginPageRoutes_CompatPort_AnswerWithoutLogin(string path, string expected)
    {
        // Arrange
        await using var server = await CompatServer.StartAsync();

        // Act
        using var response = await server.Compat.GetAsync(new Uri(path, UriKind.Relative), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await response.Content.ReadAsStringAsync(Cancel)).Should().Be(expected);
    }

    /// <summary>Verifies that nothing of the native server answers on the compat port.</summary>
    /// <param name="path">A path that exists on the native port.</param>
    [Theory]
    [InlineData("/api/v1/system/info")]
    [InlineData("/health/live")]
    [InlineData("/openapi/v1.json")]
    public async Task NativeRoute_CompatPort_IsNotFound(string path)
    {
        // Arrange
        await using var server = await CompatServer.StartAsync();

        // Act
        using var onNative = await server.Native.GetAsync(new Uri(path, UriKind.Relative), Cancel);
        using var onCompat = await server.Compat.GetAsync(new Uri(path, UriKind.Relative), Cancel);

        // Assert
        onNative.StatusCode.Should().Be(HttpStatusCode.OK);
        onCompat.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that no Jellyfin route answers on the native port, and that the native API document does not list one.</summary>
    [Fact]
    public async Task CompatRoute_NativePort_IsNotFound()
    {
        // Arrange
        await using var server = await CompatServer.StartAsync();

        // Act
        using var info = await server.Native.GetAsync(new Uri("/System/Info/Public", UriKind.Relative), Cancel);
        using var ping = await server.Native.GetAsync(new Uri("/System/Ping", UriKind.Relative), Cancel);
        using var quickConnect = await server.Native.GetAsync(new Uri("/QuickConnect/Enabled", UriKind.Relative), Cancel);
        using var publicUsers = await server.Native.GetAsync(new Uri("/Users/Public", UriKind.Relative), Cancel);
        var openApi = await server.Native.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), Cancel);

        // Assert
        info.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ping.StatusCode.Should().Be(HttpStatusCode.NotFound);
        quickConnect.StatusCode.Should().Be(HttpStatusCode.NotFound);
        publicUsers.StatusCode.Should().Be(HttpStatusCode.NotFound);
        openApi.Should().NotContain("/System/").And.NotContain("/Branding/").And.NotContain("/QuickConnect/");
    }

    /// <summary>
    /// Verifies that a request for a route the plugin does not have is answered with 404 and logged with the
    /// client's name and version, and that neither the token in the header nor the one in the query reaches the log.
    /// </summary>
    [Fact]
    public async Task UnknownRoute_CompatPort_IsLoggedWithoutTheToken()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await CompatServer.StartAsync(logs);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Plugins/Unknown/Configuration?api_key=query-secret&fields=a");
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            "MediaBrowser Client=\"Jellyfin Android TV\", Device=\"Living room\", DeviceId=\"abc\", Version=\"0.19.4\", Token=\"header-secret\"");

        // Act
        using var response = await server.Compat.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var entry = logs.Entries.Should().ContainSingle(log => log.Message.StartsWith("Unknown compat route", StringComparison.Ordinal)).Subject;
        entry.Level.Should().Be(LogLevel.Information);
        entry.Message.Should().Contain("GET /Plugins/Unknown/Configuration").And.Contain("api_key,fields").And.Contain("Jellyfin Android TV 0.19.4");
        logs.Entries.Should().NotContain(log => log.Message.Contains("secret", StringComparison.Ordinal));
    }

    /// <summary>Verifies that a token inside the path of an unknown route is not written to the log either (GAPS #28).</summary>
    [Fact]
    public async Task UnknownRoute_TokenInThePath_IsRedactedInTheLog()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await CompatServer.StartAsync(logs);

        // Act
        using var socket = await server.Compat.GetAsync(new Uri("/socket/pathsecret0123456789", UriKind.Relative), Cancel);
        using var keyed = await server.Compat.GetAsync(new Uri("/Unknown/Thing/c2VjcmV0LXRva2VuLXZhbHVlMTIz/Info", UriKind.Relative), Cancel);

        // Assert
        socket.StatusCode.Should().Be(HttpStatusCode.NotFound);
        keyed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var messages = logs.Entries.Where(log => log.Message.StartsWith("Unknown compat route", StringComparison.Ordinal)).Select(log => log.Message).ToArray();
        messages.Should().HaveCount(2);
        messages.Should().Contain(message => message.Contains("GET /socket/{redacted}", StringComparison.Ordinal));
        messages.Should().Contain(message => message.Contains("GET /Unknown/Thing/{redacted}/Info", StringComparison.Ordinal));
        logs.Entries.Should().NotContain(log => log.Message.Contains("pathsecret", StringComparison.Ordinal) || log.Message.Contains("c2VjcmV0", StringComparison.Ordinal));
    }

    /// <summary>Verifies that switching the plugin off leaves no Jellyfin route behind (the acceptance check of JFC-01).</summary>
    [Fact]
    public async Task PluginDisabled_AnyPort_HasNoCompatRoutes()
    {
        // Arrange
        await using var server = await CompatServer.StartAsync(null, "--Plugins:jellyfin_compat:Enabled=false");

        // Act
        var routes = server.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText ?? string.Empty)
            .ToArray();
        using var onCompatPort = await server.Compat.GetAsync(new Uri("/System/Info/Public", UriKind.Relative), Cancel);
        using var nativeOnCompatPort = await server.Compat.GetAsync(new Uri("/api/v1/system/info", UriKind.Relative), Cancel);

        // Assert
        routes.Should().NotBeEmpty();
        routes.Should().NotContain(route =>
            route.StartsWith("/System", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/Branding", StringComparison.OrdinalIgnoreCase)
            || route.Contains("{*path}", StringComparison.Ordinal));
        onCompatPort.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Without the plugin the second address is an ordinary address of the native server.
        nativeOnCompatPort.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>A server that listens on two loopback ports, the second one being the compat port.</summary>
    private sealed class CompatServer : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly RunningHost _running;

        private CompatServer(TestHost host, RunningHost running, int compatPort)
        {
            _host = host;
            _running = running;
            CompatPort = compatPort;
            Compat = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{compatPort}") };
        }

        public Microsoft.AspNetCore.Builder.WebApplication App => _running.App;

        public HttpClient Native => _running.Client;

        public HttpClient Compat { get; }

        public int CompatPort { get; }

        public static async Task<CompatServer> StartAsync(ILoggerProvider? logs = null, params string[] extraArgs)
        {
            var host = TestHost.Create(
            [
                $"--urls=http://127.0.0.1:0;http://127.0.0.1:0",
                $"--Plugins:jellyfin_compat:HttpPort={TestHost.DynamicCompatPortMarker}",
                .. extraArgs,
            ]);
            if (logs is not null)
            {
                host.Builder.Logging.AddProvider(logs);
            }

            var running = await host.StartAsync(cancellationToken: Cancel);
            var compatPort = new Uri(running.App.Urls.ElementAt(^2)).Port;
            return new CompatServer(host, running, compatPort);
        }

        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
            await _running.DisposeAsync();
            _host.Dispose();
        }
    }
}
