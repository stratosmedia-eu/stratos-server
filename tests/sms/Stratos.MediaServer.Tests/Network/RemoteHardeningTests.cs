// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Setup;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Network;

/// <summary>
/// Tests the hardening for servers reachable from outside (NET1-04) through the real host: the stricter limit for
/// remote callers, the setup that refuses them, and remote sign-in limited to selected accounts. The test client plays
/// a trusted reverse proxy on 127.0.0.1 and names the client in <c>X-Forwarded-For</c>.
/// </summary>
public sealed class RemoteHardeningTests
{
    private const string LimitedPath = "/test/limited";
    private const string TrustLoopback = "--Stratos:Network:TrustedProxies:0=127.0.0.1";
    private const string SelectedAccountsOnly = "--Stratos:Security:RemoteSignIn:SelectedAccountsOnly=true";
    private const string Remote = "203.0.113.7";
    private const string Home = "192.168.1.30";
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a caller outside the home network reaches the sign-in limit sooner than one at home.</summary>
    [Fact]
    public async Task RateLimit_RemoteCaller_GetsTheStricterLimit()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=4", "--Stratos:Security:RemoteAuthPermitPerMinute=2", TrustLoopback, "--Stratos:Security:Scanners:SignInBlockMinutes=0");
        await using var running = await host.StartAsync(app => app.MapGet(LimitedPath, () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Auth), Cancel);

        // Act
        var remote = new List<HttpStatusCode>();
        var home = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            remote.Add((await SendAsync(running.Client, HttpMethod.Get, LimitedPath, Remote)).StatusCode);
            home.Add((await SendAsync(running.Client, HttpMethod.Get, LimitedPath, Home)).StatusCode);
        }

        // Assert
        remote.Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests);
        home.Should().AllBeEquivalentTo(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a server waiting for its setup refuses a remote caller with 403 <c>setup.remoteCaller</c>, also with
    /// the right setup code, while a caller at home still gets the setup.
    /// </summary>
    [Fact]
    public async Task Setup_RemoteCaller_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // Act
        using var remoteStatus = await SendAsync(running.Client, HttpMethod.Get, "/api/v1/setup/status", Remote);
        using var remoteAdmin = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/setup/admin", Remote, SetupRequest());
        using var homeStatus = await SendAsync(running.Client, HttpMethod.Get, "/api/v1/setup/status", Home);

        // Assert
        remoteStatus.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(remoteStatus)).Should().Be("setup.remoteCaller");
        remoteAdmin.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodeAsync(remoteAdmin)).Should().Be("setup.remoteCaller");
        homeStatus.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a trusted proxy that names no client sends an unknown caller, which the setup refuses like a
    /// remote one (before NET1-04 it asked for the setup code).
    /// </summary>
    [Fact]
    public async Task Setup_TrustedProxyNamesNoClient_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/setup/status", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>Verifies that <c>AllowRemoteSetup</c> lets a remote caller reach the setup (a server in a data centre).</summary>
    [Fact]
    public async Task Setup_RemoteCallerWithAllowRemoteSetup_GetsTheSetup()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, "--Stratos:Security:AllowRemoteSetup=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // Act
        using var response = await SendAsync(running.Client, HttpMethod.Get, "/api/v1/setup/status", Remote);
        var status = await response.Content.ReadFromJsonAsync<SetupStatusDto>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        status!.CodeRequired.Should().BeTrue();
    }

    /// <summary>
    /// Verifies remote sign-in limited to selected accounts: an account not ticked gets the answer of a wrong password
    /// from outside and signs in at home; once the server admin ticks it, it signs in from outside too.
    /// </summary>
    [Fact]
    public async Task SignIn_SelectedAccountsOnly_RemoteNeedsTheTick()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, SelectedAccountsOnly);
        await using var running = await StartWithAdminAsync(host);

        // Act
        using var remoteBefore = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Remote, NewSignIn());
        using var home = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Home, NewSignIn());
        var tokens = (await home.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        await AllowRemoteSignInAsync(running, tokens, allowed: true);
        using var remoteAfter = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Remote, NewSignIn());

        // Assert
        remoteBefore.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CodeAsync(remoteBefore)).Should().Be("auth.invalidCredentials");
        home.StatusCode.Should().Be(HttpStatusCode.OK);
        remoteAfter.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that without the setting every account signs in from outside (the default).</summary>
    [Fact]
    public async Task SignIn_SettingOff_RemoteSignsIn()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback);
        await using var running = await StartWithAdminAsync(host);

        // Act
        using var response = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Remote, NewSignIn());

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a refresh from outside for an account without remote sign-in is refused and leaves the token
    /// unused, so the same token still works at home (a refused refresh must not end the sign-in by reuse detection).
    /// </summary>
    [Fact]
    public async Task Refresh_RemoteForAccountWithoutTick_IsRefusedAndTheTokenStillWorksAtHome()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, SelectedAccountsOnly);
        await using var running = await StartWithAdminAsync(host);
        using var home = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Home, NewSignIn());
        var tokens = (await home.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        using var remote = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/refresh", Remote, new RefreshRequest(tokens.RefreshToken));
        using var later = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/refresh", Home, new RefreshRequest(tokens.RefreshToken));

        // Assert
        remote.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await CodeAsync(remote)).Should().Be("auth.invalidToken");
        later.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that the account's flag is returned and can be switched off again.</summary>
    [Fact]
    public async Task UpdateAccount_RemoteSignInFlag_RoundTrips()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback);
        await using var running = await StartWithAdminAsync(host);
        using var home = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/auth/sign-in", Home, NewSignIn());
        var tokens = (await home.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        var on = await AllowRemoteSignInAsync(running, tokens, allowed: true);
        var off = await AllowRemoteSignInAsync(running, tokens, allowed: false);

        // Assert
        on.AllowsRemoteSignIn.Should().BeTrue();
        off.AllowsRemoteSignIn.Should().BeFalse();
    }

    private static SetupAdminRequest SetupRequest() =>
        new(Email, Password, "Ana", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "en", "en");

    private static SignInRequest NewSignIn() => new(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));

    private static async Task<RunningHost> StartWithAdminAsync(TestHost host)
    {
        var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);

        // From the home network, with the code: through the trusted proxy a request without a client is refused.
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();
        using var claimed = await SendAsync(running.Client, HttpMethod.Post, "/api/v1/setup/admin", Home, SetupRequest() with { SetupCode = File.ReadLines(code.FilePath).First() });
        claimed.StatusCode.Should().Be(HttpStatusCode.Created);
        return running;
    }

    // The admin changes the account from the home network: the accounts routes are on the administration port (D-37).
    private static async Task<AccountDto> AllowRemoteSignInAsync(RunningHost running, TokenResponse tokens, bool allowed)
    {
        using var get = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/accounts/{tokens.AccountId}");
        get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        get.Headers.TryAddWithoutValidation("X-Forwarded-For", Home);
        using var current = await running.Client.SendAsync(get, Cancel);
        var account = (await current.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;

        using var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/accounts/{tokens.AccountId}")
        {
            Content = JsonContent.Create(new UpdateAccountRequest(account.IsHousehold, account.MaxConcurrentStreams, account.RatingCountry, allowed), options: StratosJson.Options),
        };
        put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        put.Headers.TryAddWithoutValidation("X-Forwarded-For", Home);
        using var updated = await running.Client.SendAsync(put, Cancel);
        updated.IsSuccessStatusCode.Should().BeTrue();

        using var again = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/accounts/{tokens.AccountId}");
        again.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        again.Headers.TryAddWithoutValidation("X-Forwarded-For", Home);
        using var read = await running.Client.SendAsync(again, Cancel);
        return (await read.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string forwardedFor, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: StratosJson.Options);
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return problem?.Extensions is { } extensions && extensions.TryGetValue("code", out var code) ? code.GetString() : null;
    }
}
