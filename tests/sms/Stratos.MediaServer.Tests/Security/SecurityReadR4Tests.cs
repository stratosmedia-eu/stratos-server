// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Security;

/// <summary>
/// The proof tests of the independent security read SEC-R4 , adapted from its
/// appendix and turned around (SEC-04): each one shows that its finding is fixed.
/// </summary>
public sealed class SecurityReadR4Tests
{
    private const string MediaBrowserHeader =
        "MediaBrowser Client=\"Moonfin for Android\", Device=\"Galaxy A54\", DeviceId=\"a54-moonfin-1\", Version=\"2.6.0\"";

    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// H1: verifies that a Jellyfin-compatible token sent to the native refresh endpoint is refused (no native access token
    /// can be made from it), and that the refusal leaves the compat token as it was.
    /// </summary>
    [Fact]
    public async Task Refresh_CompatToken_IsRefusedAndTheCompatTokenKeepsWorking()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        var compatToken = await server.CompatTokenAsync(AdminSignIn.Email);
        using var anonymous = server.Running.NewClient();

        // Act
        using var refresh = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(compatToken), StratosJson.Options, Cancel);
        using var compatAfter = await server.CompatGetAsync("/Users/Me", compatToken);

        // Assert
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        compatAfter.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// H2: verifies that an unclosed quote in a client's <c>Forwarded</c> value cannot swallow the hop the trusted proxy
    /// appended: neither the address nor the host of the client's text is used. Since SEC-R5 M1 the proxy's appended hop
    /// is kept, so the client is the address the proxy saw, with the proxy's host, and not the proxy itself (which would
    /// be another rate-limit window).
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ForwardedValueWithUnclosedQuote_TakesNothingFromIt()
    {
        // Arrange
        var context = ProxiedContext("for=192.168.1.100;proto=https;host=evil.example;x=\", for=203.0.113.5;proto=https;host=media.example.org");

        // Act
        await RfcProxyMiddleware().InvokeAsync(context);

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
        context.Features.Get<ProxiedRequestFeature>()!.ClientFound.Should().BeTrue();
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
        context.Request.Host.Value.Should().Be("media.example.org");
    }

    /// <summary>
    /// H2: verifies that an escaped quote (<c>\"</c>) inside a quoted value does not end the value, so a client cannot
    /// reopen a quote that swallows the proxy's hop: the proxy's element is the client.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ForwardedValueWithEscapedQuote_KeepsTheProxysHop()
    {
        // Arrange
        var context = ProxiedContext("for=192.168.1.100;host=evil.example;x=\"\\\"\", for=203.0.113.5;proto=https;host=media.example.org");

        // Act
        await RfcProxyMiddleware().InvokeAsync(context);

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
        context.Request.Host.Value.Should().Be("media.example.org");
        context.Request.Scheme.Should().Be("https");
    }

    /// <summary>
    /// H2: verifies that each <c>Forwarded</c> header line is read on its own: an unclosed quote in the client's line does
    /// not reach the line the proxy added.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ForwardedLinesWithUnclosedQuoteInTheFirst_ReadsTheProxysLine()
    {
        // Arrange
        var context = ProxiedContext("for=192.168.1.100;host=evil.example;x=\"", "for=203.0.113.5;host=media.example.org");

        // Act
        await RfcProxyMiddleware().InvokeAsync(context);

        // Assert
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
        context.Request.Host.Value.Should().Be("media.example.org");
    }

    /// <summary>
    /// H2 (second read of the fix): verifies that a malformed line from the client, passed on by an outer trusted proxy
    /// that appended to it, is not turned into a home-network client by the inner proxy's line. Since SEC-R5 M1 the hop the
    /// outer proxy appended is kept, so the client is the public address it saw, never a trusted proxy.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_MalformedLineBehindTwoTrustedProxies_FindsTheHopTheOuterProxyAppended()
    {
        // Arrange: edge proxy 10.0.0.3 appended to the client's line; inner proxy 10.0.0.2 added its own line.
        var context = ProxiedContext("for=\"x, for=203.0.113.5", "for=10.0.0.3");
        var middleware = new TrustedProxyMiddleware(
            _ => Task.CompletedTask,
            Options.Create(new NetworkOptions { TrustedProxies = ["10.0.0.2", "10.0.0.3"], ForwardedHeader = ForwardedHeader.Forwarded }));

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        context.Features.Get<ProxiedRequestFeature>()!.ClientFound.Should().BeTrue();
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("203.0.113.5"));
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
    }

    /// <summary>
    /// M1: verifies that setting a PIN on a profile in use ends what was signed in to it without the PIN: the access token
    /// of a native device on it is refused at once, its refresh token no longer brings the profile back, and a Jellyfin
    /// app's token for it stops working.
    /// </summary>
    [Fact]
    public async Task SetProfilePin_ProfileInUse_DetachesItsSignInsAndEndsTheirTokens()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        var teen = await DualPortServer.CreateProfileAsync(server.Running.Client, "Teen", isAccountAdmin: false);
        var device = await server.SignInDeviceAsync(AdminSignIn.Email, AdminSignIn.Password);
        var onTeen = await DualPortServer.SwitchAsync(device.Client, teen);
        var compatToken = await server.CompatTokenAsync($"{AdminSignIn.Email}/Teen");

        // Act
        using var setPin = await server.Running.Client.PutAsJsonAsync($"/api/v1/accounts/me/profiles/{teen}/pin", new SetProfilePinRequest("7391"), StratosJson.Options, Cancel);
        using var withOldAccess = await server.NativeGetAsync("/api/v1/libraries", onTeen.AccessToken);
        var refreshed = await server.RefreshAsync(device.Tokens.RefreshToken!);
        using var compatAfter = await server.CompatGetAsync("/Users/Me", compatToken);

        // Assert
        setPin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        withOldAccess.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        refreshed.ProfileId.Should().BeNull("the device has to choose the profile again, with its PIN");
        compatAfter.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>M1: verifies that deleting a profile in use refuses the access token of a device on it at once.</summary>
    [Fact]
    public async Task DeleteProfile_ProfileInUse_EndsItsAccessTokensAtOnce()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        var teen = await DualPortServer.CreateProfileAsync(server.Running.Client, "Teen", isAccountAdmin: false);
        var onTeen = await DualPortServer.SwitchAsync((await server.SignInDeviceAsync(AdminSignIn.Email, AdminSignIn.Password)).Client, teen);

        // Act
        using var delete = await server.Running.Client.DeleteAsync($"/api/v1/accounts/me/profiles/{teen}", Cancel);
        using var withOldAccess = await server.NativeGetAsync("/api/v1/libraries", onTeen.AccessToken);

        // Assert
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        withOldAccess.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// M1: verifies that taking the account-admin right from a profile in use (on an account that is no server admin)
    /// refuses its account-admin access token at once, and that the device gets the profile back only by choosing it
    /// again, as a plain viewer.
    /// </summary>
    [Fact]
    public async Task UpdateProfile_AccountAdminDemoted_EndsItsAdminAccessTokensAtOnce()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        using (var created = await server.Running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel))
        {
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var owner = await server.SignInDeviceAsync(GuestEmail, GuestPassword);
        var parent = await DualPortServer.CreateProfileAsync(owner.Client, "Parent", isAccountAdmin: true);
        var device = await server.SignInDeviceAsync(GuestEmail, GuestPassword);
        var onParent = await DualPortServer.SwitchAsync(device.Client, parent);

        // Act
        using var demote = await owner.Client.PutAsJsonAsync(
            $"/api/v1/accounts/me/profiles/{parent}", new UpdateProfileRequest("Parent", IsKid: false, IsAccountAdmin: false), StratosJson.Options, Cancel);
        using var withOldAccess = await server.NativeGetAsync("/api/v1/libraries", onParent.AccessToken);
        var refreshed = await server.RefreshAsync(device.Tokens.RefreshToken!);
        device.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        var chosenAgain = await DualPortServer.SwitchAsync(device.Client, parent);

        // Assert
        onParent.Role.Should().Be(UserRole.AccountAdmin);
        demote.StatusCode.Should().Be(HttpStatusCode.OK);
        withOldAccess.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        refreshed.ProfileId.Should().BeNull();
        chosenAgain.ProfileId.Should().Be(parent);
        chosenAgain.Role.Should().Be(UserRole.Viewer);
    }

    /// <summary>
    /// M2: verifies that the device is checked before the password: a broken device name is a 400 whether the password is
    /// right or wrong (no oracle), and neither answer clears the wrong-password count, so the next attempt after five
    /// wrong passwords is still throttled.
    /// </summary>
    [Fact]
    public async Task SignIn_InvalidDevice_AnswersTheSameForAnyPasswordAndKeepsTheThrottle()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        using var anonymous = server.Running.NewClient();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var wrong = await SignInAsync(anonymous, "Kriva-Lozinka-2026!", "TV");
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // Act
        using var probeRight = await SignInAsync(anonymous, AdminSignIn.Password, "TV\u0007");
        using var probeWrong = await SignInAsync(anonymous, "Kriva-Lozinka-2026!", "TV\u0007");
        using var fifthWrong = await SignInAsync(anonymous, "Kriva-Lozinka-2026!", "TV");
        using var afterFive = await SignInAsync(anonymous, AdminSignIn.Password, "TV");

        // Assert
        probeRight.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        probeWrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        fifthWrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        afterFive.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// M2: verifies the same order on the compatible sign-in: an empty device id is refused whether the password is right
    /// or wrong, and neither clears the wrong-password count.
    /// </summary>
    [Fact]
    public async Task AuthenticateByName_InvalidDevice_AnswersTheSameForAnyPasswordAndKeepsTheThrottle()
    {
        // Arrange
        await using var server = await DualPortServer.StartAsync();
        const string NoDeviceId = "MediaBrowser Client=\"a\", Device=\"b\", DeviceId=\" \", Version=\"1\"";
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var wrong = await server.CompatSignInAsync(AdminSignIn.Email, "Kriva-Lozinka-2026!");
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // Act
        using var probeRight = await server.CompatSignInAsync(AdminSignIn.Email, AdminSignIn.Password, NoDeviceId);
        using var probeWrong = await server.CompatSignInAsync(AdminSignIn.Email, "Kriva-Lozinka-2026!", NoDeviceId);
        using var fifthWrong = await server.CompatSignInAsync(AdminSignIn.Email, "Kriva-Lozinka-2026!");
        using var afterFive = await server.CompatSignInAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Assert
        probeRight.StatusCode.Should().Be(probeWrong.StatusCode);
        probeRight.StatusCode.Should().NotBe(HttpStatusCode.OK);
        fifthWrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        afterFive.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// M3: verifies that a home-network caller cannot get a second rate-limit window by adding a forwarding header nobody
    /// trusts: its address keeps one partition whatever the headers.
    /// </summary>
    [Fact]
    public async Task AuthRateLimit_LanCallerAddsUntrustedForwardingHeader_StaysInItsPartition()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=2", "--Stratos:Security:RemoteAuthPermitPerMinute=2");
        host.Builder.Services.Insert(0, ServiceDescriptor.Singleton<IStartupFilter>(new FakeLanAddressStartupFilter()));
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        using var client = running.NewClient();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var used = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest($"unknown-{attempt}"), StratosJson.Options, Cancel);
            used.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh")
        {
            Content = JsonContent.Create(new RefreshRequest("unknown-forwarded"), options: StratosJson.Options),
        };
        request.Headers.Add("X-Forwarded-For", "203.0.113.1");

        // Act
        using var forwarded = await client.SendAsync(request, Cancel);

        // Assert
        forwarded.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// M3: verifies that a client on the same address as the trusted proxy (an app on the server's own machine behind a
    /// local proxy) is found, and counts as on the home network.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ClientOnTheProxysAddress_IsFound()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.1");
        context.Request.Headers["X-Forwarded-For"] = "192.168.1.1";
        var middleware = new TrustedProxyMiddleware(_ => Task.CompletedTask, Options.Create(new NetworkOptions { TrustedProxies = ["192.168.1.1"] }));

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        context.Features.Get<ProxiedRequestFeature>()!.ClientFound.Should().BeTrue();
        RequestOrigin.IsLocalNetwork(context).Should().BeTrue();
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string password, string deviceName) =>
        client.PostAsJsonAsync(
            "/api/v1/auth/sign-in",
            new SignInRequest(AdminSignIn.Email, password, new DeviceInfoDto(Guid.CreateVersion7(), deviceName, "Client", "1.0")),
            StratosJson.Options,
            Cancel);

    private static DefaultHttpContext ProxiedContext(params string[] forwarded)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.2");
        context.Connection.RemotePort = 50123;
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("127.0.0.1:8790");
        context.Request.Headers["Forwarded"] = forwarded;
        return context;
    }

    private static TrustedProxyMiddleware RfcProxyMiddleware() =>
        new(_ => Task.CompletedTask, Options.Create(new NetworkOptions { TrustedProxies = ["10.0.0.2"], ForwardedHeader = ForwardedHeader.Forwarded }));

    /// <summary>Makes every request come from a home-network address that is not the server's own.</summary>
    private sealed class FakeLanAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(step => context =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.50");
                    return step(context);
                });
                next(app);
            };
    }

    /// <summary>A signed-in native device: its client, with the access token set, and the tokens of its sign-in.</summary>
    private sealed record SignedInDevice(HttpClient Client, TokenResponse Tokens);

    /// <summary>A host with the native port and the Jellyfin-compatible port, with the server admin signed in on the native one.</summary>
    private sealed class DualPortServer : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly HttpClient _compat;
        private readonly List<HttpClient> _devices = [];

        private DualPortServer(TestHost host, RunningHost running, HttpClient compat)
        {
            _host = host;
            Running = running;
            _compat = compat;
        }

        public RunningHost Running { get; }

        public static async Task<DualPortServer> StartAsync()
        {
            var port = GetFreePort();
            var host = TestHost.Create($"--urls=http://127.0.0.1:0;http://127.0.0.1:{port}", $"--Plugins:jellyfin_compat:HttpPort={port}");
            var running = await host.StartAsync(cancellationToken: Cancel);
            await running.SignInAsAdminAsync(Cancel);
            return new DualPortServer(host, running, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") });
        }

        public static async Task<Guid> CreateProfileAsync(HttpClient accountAdmin, string name, bool isAccountAdmin)
        {
            using var response = await accountAdmin.PostAsJsonAsync("/api/v1/accounts/me/profiles", new CreateProfileRequest(name, IsAccountAdmin: isAccountAdmin), StratosJson.Options, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            return (await response.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel))!.Id;
        }

        /// <summary>Signs a new native device in, with its access token set.</summary>
        public async Task<SignedInDevice> SignInDeviceAsync(string email, string password)
        {
            var client = Running.NewClient();
            _devices.Add(client);
            using var response = await client.PostAsJsonAsync(
                "/api/v1/auth/sign-in",
                new SignInRequest(email, password, new DeviceInfoDto(Guid.CreateVersion7(), "Tablet", "Stratos", "1.0")),
                StratosJson.Options,
                Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return new SignedInDevice(client, tokens);
        }

        public static async Task<TokenResponse> SwitchAsync(HttpClient device, Guid profileId)
        {
            using var response = await device.PostAsJsonAsync("/api/v1/auth/profile", new SwitchProfileRequest(profileId), StratosJson.Options, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        }

        public async Task<TokenResponse> RefreshAsync(string refreshToken)
        {
            using var anonymous = Running.NewClient();
            using var response = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(refreshToken), StratosJson.Options, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        }

        public async Task<HttpResponseMessage> NativeGetAsync(string url, string accessToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var anonymous = Running.NewClient();
            return await anonymous.SendAsync(request, Cancel);
        }

        public Task<HttpResponseMessage> CompatSignInAsync(string userName, string password, string header = MediaBrowserHeader)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/Users/AuthenticateByName")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { Username = userName, Pw = password }), Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("Authorization", header);
            return _compat.SendAsync(request, Cancel);
        }

        public async Task<string> CompatTokenAsync(string userName)
        {
            using var response = await CompatSignInAsync(userName, AdminSignIn.Password);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        public Task<HttpResponseMessage> CompatGetAsync(string url, string token)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Emby-Token", token);
            return _compat.SendAsync(request, Cancel);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var device in _devices)
            {
                device.Dispose();
            }

            _compat.Dispose();
            await Running.DisposeAsync();
            _host.Dispose();
        }

        private static int GetFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
