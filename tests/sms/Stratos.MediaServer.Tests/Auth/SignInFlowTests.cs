// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// The sign-in flow through the real host (AUTH-04 acceptance): sign in, use the access token, refresh with rotation,
/// the 30-second grace, reuse detection that ends the sign-in, sign-out, and expiry (DECISIONS.md D-16).
/// </summary>
public sealed class SignInFlowTests
{
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";
    private const string ProbeUrl = "/test/signed-in";
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 18, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies a sign-in of the server admin, whose account has one profile without a PIN: 200 with both tokens, the
    /// profile already chosen with its role, no caching allowed, and the access token opens a protected endpoint.
    /// </summary>
    [Fact]
    public async Task SignIn_RightPassword_ReturnsTokensThatWork()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn(), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        tokens!.Role.Should().Be(UserRole.ServerAdmin);
        tokens.ProfileId.Should().NotBeNull();
        tokens.ExpiresAt.Should().Be(_start.AddMinutes(15));
        tokens.RefreshToken.Should().NotBeNullOrEmpty();
        tokens.RefreshTokenExpiresAt.Should().Be(_start.AddDays(30));
        (await ProbeAsync(running, tokens.AccessToken)).Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that a wrong password and an unknown e-mail address get the same 401 with the same text.</summary>
    [Fact]
    public async Task SignIn_WrongPasswordOrUnknownEmail_GetsTheSameAnswer()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var wrongPassword = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn() with { Password = "Kriva-Lozinka-2026!" }, StratosJson.Options, Cancel);
        using var unknownEmail = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn() with { Email = "nobody@example.test" }, StratosJson.Options, Cancel);

        // Assert
        wrongPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownEmail.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var first = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        var second = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        first!.Detail.Should().Be(second!.Detail);
        first.Extensions!["code"].GetString().Should().Be("auth.invalidCredentials");
    }

    /// <summary>
    /// Verifies the throttle through the API (AUTH-04.9): after five wrong passwords the next attempt gets 429 with a
    /// Retry-After, even with the right password; after the wait the right password works (no lockout).
    /// </summary>
    [Fact]
    public async Task SignIn_AfterFiveWrongPasswords_WaitsThenWorks()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn() with { Password = "Kriva-Lozinka-2026!" }, StratosJson.Options, Cancel);
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // Act
        using var throttled = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn(), StratosJson.Options, Cancel);
        clock.Advance(TimeSpan.FromSeconds(1));
        using var afterTheWait = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn(), StratosJson.Options, Cancel);

        // Assert
        throttled.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        throttled.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(1));
        (await throttled.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel))!.Extensions!["code"].GetString().Should().Be("auth.tooManyAttempts");
        afterTheWait.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that device details that are missing or empty are a 400, after the password was checked.</summary>
    [Fact]
    public async Task SignIn_DeviceWithoutName_Returns400()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await running.Client.PostAsJsonAsync(
            "/api/v1/auth/sign-in", NewSignIn() with { Device = new DeviceInfoDto(Guid.CreateVersion7(), " ", "SMP", "1.0") }, StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel))!.Extensions!["code"].GetString().Should().Be("signIn.deviceInvalid");
    }

    /// <summary>
    /// Verifies rotation: a refresh gives a new refresh token and a new working access token; the same refresh token
    /// shown again within 30 seconds gets yet another one (a retry), and the one handed out before stays valid.
    /// </summary>
    [Fact]
    public async Task Refresh_FirstUseAndRetryWithinGrace_BothWork()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var signedIn = await SignInAsync(running);
        clock.Advance(TimeSpan.FromMinutes(14));

        // Act
        var first = await RefreshAsync(running, signedIn.RefreshToken!);
        clock.Advance(TimeSpan.FromSeconds(20));
        var retry = await RefreshAsync(running, signedIn.RefreshToken!);

        // Assert
        first.Status.Should().Be(HttpStatusCode.OK);
        retry.Status.Should().Be(HttpStatusCode.OK);
        first.Tokens!.RefreshToken.Should().NotBe(signedIn.RefreshToken).And.NotBe(retry.Tokens!.RefreshToken);
        (await ProbeAsync(running, first.Tokens.AccessToken)).Should().Be(HttpStatusCode.OK);
        (await RefreshAsync(running, first.Tokens.RefreshToken!)).Status.Should().Be(HttpStatusCode.OK);
        (await RefreshAsync(running, retry.Tokens.RefreshToken!)).Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies reuse detection (AUTH-04 acceptance): a refresh token shown again after the grace window ends the whole
    /// sign-in. The thief gets 401, and so does the rightful client's newer refresh token and its access token, at once.
    /// </summary>
    [Fact]
    public async Task Refresh_ReusedAfterGrace_EndsTheWholeSignIn()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var signedIn = await SignInAsync(running);
        var rotated = await RefreshAsync(running, signedIn.RefreshToken!);
        clock.Advance(TimeSpan.FromSeconds(31));

        // Act
        var reuse = await RefreshAsync(running, signedIn.RefreshToken!);

        // Assert
        reuse.Status.Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshAsync(running, rotated.Tokens!.RefreshToken!)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await ProbeAsync(running, rotated.Tokens.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await ProbeAsync(running, signedIn.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies sign-out: 204, then the access token is refused at once (not only when it expires), the refresh token
    /// is refused, and another sign-in of the same account keeps working.
    /// </summary>
    [Fact]
    public async Task Logout_SignedIn_EndsOnlyThisSignIn()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var phone = await SignInAsync(running);
        var tv = await SignInAsync(running);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sign-out");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", phone.AccessToken);

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ProbeAsync(running, phone.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshAsync(running, phone.RefreshToken!)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await ProbeAsync(running, tv.AccessToken)).Should().Be(HttpStatusCode.OK);
        (await RefreshAsync(running, tv.RefreshToken!)).Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies expiry: an unused refresh token stops after 30 days, and a sign-in that keeps refreshing stops after 180.</summary>
    [Fact]
    public async Task Refresh_AfterThirtyDaysOrAfterTheAbsoluteEnd_IsExpired()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var idle = await SignInAsync(running);
        var busy = await SignInAsync(running);

        // Act
        var current = busy.RefreshToken!;
        for (var week = 0; week < 25; week++)
        {
            clock.Advance(TimeSpan.FromDays(7));
            var step = await RefreshAsync(running, current);
            step.Status.Should().Be(HttpStatusCode.OK, "week {0} is inside the 180 days", week + 1);
            current = step.Tokens!.RefreshToken!;
        }

        var idleAfterMonths = await RefreshAsync(running, idle.RefreshToken!);
        clock.Advance(TimeSpan.FromDays(6));
        var beyondTheEnd = await RefreshAsync(running, current);

        // Assert
        idleAfterMonths.Status.Should().Be(HttpStatusCode.Unauthorized);
        idleAfterMonths.Code.Should().Be("auth.tokenExpired");
        beyondTheEnd.Status.Should().Be(HttpStatusCode.Unauthorized);
        beyondTheEnd.Code.Should().Be("auth.tokenExpired");
    }

    /// <summary>Verifies that a refresh token that is unknown, empty, or absurdly long is a 401, and that a request without any is too.</summary>
    /// <param name="token">The refresh token sent.</param>
    [Theory]
    [InlineData("not-a-token")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Refresh_UnknownToken_Returns401(string? token)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        var result = await RefreshAsync(running, token);
        var huge = await RefreshAsync(running, new string('a', 100_000));

        // Assert
        result.Status.Should().Be(HttpStatusCode.Unauthorized);
        result.Code.Should().Be("auth.invalidToken");
        huge.Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that neither the password nor any token reaches a log entry, at any level, through a whole sign-in, refresh, and sign-out.</summary>
    [Fact]
    public async Task WholeFlow_AtTraceLevel_LogsNoSecret()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        var signedIn = await SignInAsync(running);
        var refreshed = await RefreshAsync(running, signedIn.RefreshToken!);
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sign-out");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.Tokens!.AccessToken);
        (await running.Client.SendAsync(logout, Cancel)).Dispose();

        // Assert
        string[] secrets = [Password, signedIn.AccessToken, signedIn.RefreshToken!, refreshed.Tokens.AccessToken, refreshed.Tokens.RefreshToken!];
        logs.Entries.Should().NotBeEmpty();
        logs.Entries.Select(entry => entry.Message + entry.Exception).Should().AllSatisfy(text => text.Should().NotContainAny(secrets));
    }

    private static SignInRequest NewSignIn() =>
        new(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Living room TV", "Stratos Media Player", "0.1.0"));

    private static async Task<RunningHost> StartAsync(TestHost host, TimeProvider clock)
    {
        host.Builder.Services.AddSingleton(clock);
        var running = await host.StartAsync(
            app => app.MapGet(ProbeUrl, () => Results.Ok()).RequireAuthorization(),
            Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        var setup = new SetupAdminRequest(Email, Password, "Ana", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "hr");
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setup, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        return running;
    }

    private static async Task<TokenResponse> SignInAsync(RunningHost running)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", NewSignIn(), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<(HttpStatusCode Status, TokenResponse? Tokens, string? Code)> RefreshAsync(RunningHost running, string? token)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(token), StratosJson.Options, Cancel);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel), null);
        }

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return (response.StatusCode, null, problem?.Extensions is { } extensions && extensions.TryGetValue("code", out var code) ? code.GetString() : null);
    }

    private static async Task<HttpStatusCode> ProbeAsync(RunningHost running, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ProbeUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await running.Client.SendAsync(request, Cancel);
        return response.StatusCode;
    }
}
