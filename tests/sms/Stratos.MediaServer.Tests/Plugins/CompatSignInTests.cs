// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Sign-in of Jellyfin apps on the compatible port (JFC-02, AUTH-04.8, DECISIONS.md D-04 and D-16), through the real host:
/// the sign-in answer, every token form, profiles as users, the boundary between the two APIs, sign-out, and the
/// Jellyfin-style answers for errors.
/// </summary>
public sealed class CompatSignInTests
{
    private const string Header = "MediaBrowser Client=\"Moonfin for Android\", Device=\"Galaxy A54\", DeviceId=\"a54-moonfin-1\", Version=\"2.6.0\"";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the sign-in as Moonfin does it: 200 with Jellyfin's shape (PascalCase, ids without dashes), the server
    /// admin's default profile as the user with administrator rights, the session with the app's device, no caching.
    /// </summary>
    [Fact]
    public async Task AuthenticateByName_AccountEmail_ReturnsJellyfinsAnswerForTheDefaultProfile()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();

        // Act
        using var response = await server.SignInAsync(AdminSignIn.Email, AdminSignIn.Password);
        var json = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        root.GetProperty("AccessToken").GetString().Should().NotBeNullOrEmpty();
        root.GetProperty("ServerId").GetString().Should().MatchRegex("^[0-9a-f]{32}$");
        var user = root.GetProperty("User");
        user.GetProperty("Name").GetString().Should().Be("Admin");
        user.GetProperty("Id").GetString().Should().Be(server.AdminProfileId.ToString("N"));
        user.GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeTrue();
        user.GetProperty("HasPassword").GetBoolean().Should().BeTrue();
        root.GetProperty("SessionInfo").GetProperty("DeviceId").GetString().Should().Be("a54-moonfin-1");
        root.GetProperty("SessionInfo").GetProperty("Client").GetString().Should().Be("Moonfin for Android");
    }

    /// <summary>Verifies every form Jellyfin apps send the token in: the MediaBrowser header, X-Emby-Token, and api_key in the query.</summary>
    /// <param name="form">How the token is sent.</param>
    [Theory]
    [InlineData("authorization")]
    [InlineData("x-emby-token")]
    [InlineData("api_key")]
    [InlineData("ApiKey")]
    public async Task UsersMe_TokenInEachForm_ReturnsTheUser(string form)
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var token = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        using var request = new HttpRequestMessage(HttpMethod.Get, form is "api_key" or "ApiKey" ? $"/Users/Me?{form}={token}" : "/Users/Me");
        if (form == "authorization")
        {
            request.Headers.TryAddWithoutValidation("Authorization", Header + $", Token=\"{token}\"");
        }
        else if (form == "x-emby-token")
        {
            request.Headers.Add("X-Emby-Token", token);
        }

        // Act
        using var response = await server.Compat.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var user = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        user.RootElement.GetProperty("Name").GetString().Should().Be("Admin");
    }

    /// <summary>
    /// Verifies the user name with a profile (<c>e-mail/Profile</c>): it signs in to that profile, which is no
    /// administrator; an unknown profile name gets the same 401 as a wrong password.
    /// </summary>
    [Fact]
    public async Task AuthenticateByName_EmailWithProfileName_SignsInToThatProfile()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var kidId = await server.AddProfileAsync("Mia");

        // Act
        var token = await server.TokenAsync($"{AdminSignIn.Email}/mia", AdminSignIn.Password);
        using var me = await server.GetAsync("/Users/Me", token);
        using var unknown = await server.SignInAsync($"{AdminSignIn.Email}/Nobody", AdminSignIn.Password);

        // Assert
        using var user = JsonDocument.Parse(await me.Content.ReadAsStringAsync(Cancel));
        user.RootElement.GetProperty("Id").GetString().Should().Be(kidId.ToString("N"));
        user.RootElement.GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        unknown.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the boundary between the two APIs (JFC-02 acceptance, D-04): a compat token opens nothing on the native
    /// port, and a native access token opens nothing on the compat port.
    /// </summary>
    [Fact]
    public async Task Tokens_OfOneApi_AreRefusedByTheOther()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var compatToken = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var nativeWithCompat = new HttpRequestMessage(HttpMethod.Get, "/api/v1/accounts/me");
        nativeWithCompat.Headers.Authorization = new AuthenticationHeaderValue("Bearer", compatToken);
        nativeWithCompat.Headers.Add("X-Emby-Token", compatToken);
        using var nativeAnswer = await server.Running.NewClient().SendAsync(nativeWithCompat, Cancel);
        using var compatWithNative = await server.GetAsync("/Users/Me", server.NativeAccessToken);

        // Assert
        nativeAnswer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        compatWithNative.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies sign-out (JFC-02 acceptance): 204, and the token is refused afterwards.</summary>
    [Fact]
    public async Task SessionsLogout_SignedIn_EndsTheToken()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var token = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var logout = await server.SendAsync(HttpMethod.Post, "/Sessions/Logout", token);
        using var after = await server.GetAsync("/Users/Me", token);

        // Assert
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies Jellyfin's error answers on the compat port (GAPS #37): a wrong password and a missing token are an empty
    /// 401, an unknown route an empty 404, another user's id an empty 404, and Quick Connect says it is disabled, as a
    /// Jellyfin server with Quick Connect off does. No Stratos Problem Details anywhere.
    /// </summary>
    [Fact]
    public async Task Errors_CompatPort_LookLikeJellyfins()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var token = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var wrongPassword = await server.SignInAsync(AdminSignIn.Email, "Kriva-Lozinka-2026!");
        using var noToken = await server.GetAsync("/Users/Me", null);
        using var unknownRoute = await server.GetAsync("/Plugins/Unknown/Configuration", token);
        using var otherUser = await server.GetAsync($"/Users/{Guid.CreateVersion7():N}", token);
        using var quickConnect = await server.SendAsync(HttpMethod.Post, "/QuickConnect/Initiate", null);

        // Assert
        foreach (var (response, status) in new[] { (wrongPassword, HttpStatusCode.Unauthorized), (noToken, HttpStatusCode.Unauthorized), (unknownRoute, HttpStatusCode.NotFound), (otherUser, HttpStatusCode.NotFound) })
        {
            response.StatusCode.Should().Be(status);
            (await response.Content.ReadAsStringAsync(Cancel)).Should().BeEmpty("{0} answers like Jellyfin", response.RequestMessage!.RequestUri);
        }

        quickConnect.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await quickConnect.Content.ReadAsStringAsync(Cancel)).Should().Be("\"Quick connect is disabled\"");
    }

    /// <summary>Verifies the system information: for the server admin, without any server path; refused for a profile that is no administrator.</summary>
    [Fact]
    public async Task SystemInfo_AdminAndNotAdmin_AnswersOnlyTheAdmin()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        await server.AddProfileAsync("Mia");
        var admin = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var kid = await server.TokenAsync($"{AdminSignIn.Email}/Mia", AdminSignIn.Password);

        // Act
        using var asAdmin = await server.GetAsync("/System/Info", admin);
        using var asKid = await server.GetAsync("/System/Info", kid);

        // Assert
        asAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
        using var info = JsonDocument.Parse(await asAdmin.Content.ReadAsStringAsync(Cancel));
        info.RootElement.GetProperty("ProgramDataPath").GetString().Should().BeEmpty();
        info.RootElement.GetProperty("StartupWizardCompleted").GetBoolean().Should().BeTrue();
        asKid.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Verifies ADMNET-01g.1: a server admin calling the compat port from outside the home network gets what any profile gets:
    /// no system information and only themselves in <c>/Users</c>; from the home network the same token gets both.
    /// </summary>
    [Fact]
    public async Task AdminAnswers_ServerAdminFromOutside_AnswersLikeAnyProfile()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        await server.AddProfileAsync("Mia");
        var admin = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var infoOutside = await OutsideAsync(server, "/System/Info", admin);
        using var usersOutside = await OutsideAsync(server, "/Users", admin);
        using var infoHome = await server.GetAsync("/System/Info", admin);
        using var usersHome = await server.GetAsync("/Users", admin);

        // Assert
        infoOutside.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        infoHome.StatusCode.Should().Be(HttpStatusCode.OK);
        using var outside = JsonDocument.Parse(await usersOutside.Content.ReadAsStringAsync(Cancel));
        using var home = JsonDocument.Parse(await usersHome.Content.ReadAsStringAsync(Cancel));
        outside.RootElement.GetArrayLength().Should().Be(1);
        outside.RootElement[0].GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        home.RootElement.GetArrayLength().Should().Be(2, "the admin's profile and Mia");
    }

    /// <summary>
    /// Verifies ADMNET-01h.1: a server admin outside the home network is not shown as an administrator, in the sign-in answer
    /// or in <c>/Users/Me</c>, so a Jellyfin app shows no admin menus that then fail; at home both say administrator.
    /// </summary>
    [Fact]
    public async Task UserFlag_ServerAdminFromOutside_IsNotAdministrator()
    {
        // Arrange
        await using var server = await CompatHost.StartAsync();
        var admin = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var meOutside = await OutsideAsync(server, "/Users/Me", admin);
        using var meHome = await server.GetAsync("/Users/Me", admin);
        using var signInOutside = await server.SignInAsync(AdminSignIn.Email, AdminSignIn.Password, "203.0.113.7");

        // Assert
        using var outside = JsonDocument.Parse(await meOutside.Content.ReadAsStringAsync(Cancel));
        using var home = JsonDocument.Parse(await meHome.Content.ReadAsStringAsync(Cancel));
        outside.RootElement.GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        home.RootElement.GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeTrue();
        if (signInOutside.StatusCode == HttpStatusCode.OK)
        {
            using var answer = JsonDocument.Parse(await signInOutside.Content.ReadAsStringAsync(Cancel));
            answer.RootElement.GetProperty("User").GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        }
    }

    /// <summary>
    /// Verifies that the compat sign-in shares the native throttle (JFC-02.3): after five wrong passwords the next attempt
    /// is a 429; and that no password, token, or api_key value reaches a log line.
    /// </summary>
    [Fact]
    public async Task AuthenticateByName_FiveWrongPasswords_IsThrottledAndLogsNoSecret()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await CompatHost.StartAsync(logs);
        var token = await server.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        (await server.GetAsync($"/Users/Me?api_key={token}", null)).Dispose();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await server.SignInAsync(AdminSignIn.Email, "Kriva-Lozinka-2026!")).Dispose();
        }

        // Act
        using var throttled = await server.SignInAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Assert
        throttled.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        logs.Entries.Select(entry => entry.Message + entry.Exception).Should().AllSatisfy(
            text => text.Should().NotContainAny(AdminSignIn.Password, "Kriva-Lozinka-2026!", token));
    }

    // A forwarding header that no trusted proxy sent makes the request a caller from outside the home network.
    private static Task<HttpResponseMessage> OutsideAsync(CompatHost server, string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Emby-Token", token);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        return server.Compat.SendAsync(request, Cancel);
    }

    private sealed class CompatHost : IAsyncDisposable
    {
        private readonly TestHost _host;

        private CompatHost(TestHost host, RunningHost running, HttpClient compat)
        {
            _host = host;
            Running = running;
            Compat = compat;
        }

        public RunningHost Running { get; }

        public HttpClient Compat { get; }

        public Guid AdminProfileId { get; private set; }

        public string NativeAccessToken { get; private set; } = string.Empty;

        public static async Task<CompatHost> StartAsync(ILoggerProvider? logs = null)
        {
            var compatPort = GetFreePort();
            string[] args = [$"--urls=http://127.0.0.1:0;http://127.0.0.1:{compatPort}", $"--Plugins:jellyfin_compat:HttpPort={compatPort}"];

            // With logs collected, everything is logged, as an admin who debugs would set it: the check then holds for any level.
            var host = TestHost.Create(logs is null ? args : [.. args, "--Logging:LogLevel:Default=Trace", "--Logging:LogLevel:Microsoft.AspNetCore=Trace"]);
            if (logs is not null)
            {
                host.Builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
            }

            var running = await host.StartAsync(cancellationToken: Cancel);
            var server = new CompatHost(host, running, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{compatPort}") });
            var tokens = await running.SignInAsAdminAsync(Cancel);
            server.AdminProfileId = tokens.ProfileId!.Value;
            server.NativeAccessToken = tokens.AccessToken;
            return server;
        }

        public Task<HttpResponseMessage> SignInAsync(string userName, string password, string? forwardedFor = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/Users/AuthenticateByName")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { Username = userName, Pw = password }), Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("Authorization", Header);
            if (forwardedFor is not null)
            {
                request.Headers.Add("X-Forwarded-For", forwardedFor);
            }

            return Compat.SendAsync(request, Cancel);
        }

        public async Task<string> TokenAsync(string userName, string password)
        {
            using var response = await SignInAsync(userName, password);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        public Task<HttpResponseMessage> GetAsync(string url, string? token) => SendAsync(HttpMethod.Get, url, token);

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token)
        {
            var request = new HttpRequestMessage(method, url);
            if (token is not null)
            {
                request.Headers.Add("X-Emby-Token", token);
            }

            return Compat.SendAsync(request, Cancel);
        }

        public async Task<Guid> AddProfileAsync(string name)
        {
            await using var scope = Running.App.Services.CreateAsyncScope();
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(AdminSignIn.Email, Cancel))!;

            // PROF-12: the admin profile needs a PIN before the account can have a kids profile. The compatible sign-in ignores PINs.
            (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, account.Profiles[0].Id, "7392", Cancel)).IsSuccess.Should().BeTrue();
            var created = await scope.ServiceProvider.GetRequiredService<CreateProfileHandler>().HandleAsync(account.Id, new CreateProfileRequest(name, IsKid: true), Cancel);
            return created.Value;
        }

        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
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
