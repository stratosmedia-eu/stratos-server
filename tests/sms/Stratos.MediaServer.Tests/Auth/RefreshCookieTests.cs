// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// The HttpOnly refresh cookie of the browser build (AUTH-WEB-01): set on sign-in, rotated by a refresh, cleared when the
/// token is rejected and on sign-out, only in cookie mode (the <c>X-Stratos-Client: web</c> header); the body mode is unchanged.
/// </summary>
public sealed class RefreshCookieTests
{
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";
    private const string CookieName = "stratos_refresh";
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 18, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a cookie-mode sign-in sets an HttpOnly, SameSite=Strict cookie scoped to the auth routes for 30 days, and no refresh token in the body.</summary>
    [Fact]
    public async Task SignIn_WebHeader_SetsHttpOnlyCookieAndKeepsTokenOutOfBody()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        tokens!.AccessToken.Should().NotBeNullOrEmpty();
        tokens.RefreshToken.Should().BeNull();
        tokens.RefreshTokenExpiresAt.Should().BeNull();
        var cookie = SetCookieOf(response)!;
        cookie.Should().StartWith(CookieName + "=");
        cookie.ToLowerInvariant().Should().Contain("httponly").And.Contain("samesite=strict").And.Contain("path=/api/v1/auth").And.Contain("max-age=2592000");
    }

    /// <summary>Verifies that without the header the answer is as before: the token in the body and no cookie.</summary>
    [Fact]
    public async Task SignIn_NoHeader_KeepsBodyModeAndSetsNoCookie()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: false);

        // Assert
        SetCookieOf(response).Should().BeNull();
        (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!.RefreshToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>Verifies that a refresh by cookie answers with a new access token and a new, different cookie.</summary>
    [Fact]
    public async Task Refresh_Cookie_RotatesTheCookie()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var first = await SignInWebAsync(running);

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: first);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!.RefreshToken.Should().BeNull();
        ValueOf(SetCookieOf(response)!).Should().NotBe(first);
    }

    /// <summary>Verifies that an old cookie shown again after the grace is rejected and the cookie is deleted.</summary>
    [Fact]
    public async Task Refresh_OldCookieReused_IsRejectedAndCleared()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, clock);
        var first = await SignInWebAsync(running);
        using var rotation = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: first);
        rotation.StatusCode.Should().Be(HttpStatusCode.OK);
        clock.Advance(TimeSpan.FromSeconds(31));

        // Act
        using var reuse = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: first);

        // Assert
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        IsDeleted(SetCookieOf(reuse)).Should().BeTrue();
    }

    /// <summary>Verifies that the cookie is not read without the client header: refused, and the cookie still works afterwards.</summary>
    [Fact]
    public async Task Refresh_CookieWithoutHeader_IsRefusedAndNotUsed()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var cookie = await SignInWebAsync(running);

        // Act
        using var withoutHeader = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: false, cookie: cookie);
        using var withHeader = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: cookie);

        // Assert
        withoutHeader.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        SetCookieOf(withoutHeader).Should().BeNull();
        withHeader.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that sign-out deletes the cookie and that the cookie's token no longer refreshes.</summary>
    [Fact]
    public async Task SignOut_ClearsTheCookieAndEndsTheSignIn()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        using var signIn = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true);
        var access = (await signIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!.AccessToken;
        var cookie = ValueOf(SetCookieOf(signIn)!);

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sign-out");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var plain = Plain(running);
        using var signOut = await plain.SendAsync(request, Cancel);
        using var after = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: cookie);

        // Assert
        signOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        IsDeleted(SetCookieOf(signOut)).Should().BeTrue();
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that the administration port never uses the cookie (D-37): the header is ignored there, and honoured on the media port.</summary>
    [Fact]
    public void IsRequested_AdminPort_IgnoresTheHeader()
    {
        // Arrange
        var admin = new Stratos.MediaServer.AdminListener.AdminListenerOptions { HttpPort = 8791 };
        var onAdmin = new DefaultHttpContext();
        onAdmin.Request.Headers["X-Stratos-Client"] = "web";
        onAdmin.Connection.LocalPort = 8791;
        var onMedia = new DefaultHttpContext();
        onMedia.Request.Headers["X-Stratos-Client"] = "web";
        onMedia.Connection.LocalPort = Stratos.MediaServer.Configuration.StratosOptions.DefaultHttpPort;

        // Assert
        Stratos.MediaServer.Endpoints.RefreshCookie.IsRequested(onAdmin, admin).Should().BeFalse();
        Stratos.MediaServer.Endpoints.RefreshCookie.IsRequested(onMedia, admin).Should().BeTrue();
        Stratos.MediaServer.Endpoints.RefreshCookie.IsRequested(new DefaultHttpContext(), admin).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a request the trusted-proxy middleware has marked HTTPS (it sets the scheme from a trusted
    /// <c>X-Forwarded-Proto: https</c>, see its own tests) gets a Secure cookie, and a plain one does not.
    /// </summary>
    [Fact]
    public void IsSecure_RequestSchemeHttps_IsTrueOnlyForHttps()
    {
        // Arrange
        var services = new ServiceCollection().AddSingleton(Microsoft.Extensions.Options.Options.Create(new Stratos.MediaServer.Security.SecurityOptions())).BuildServiceProvider();
        var https = new DefaultHttpContext { RequestServices = services };
        https.Request.Scheme = "https";
        var http = new DefaultHttpContext { RequestServices = services };

        // Assert
        Stratos.MediaServer.Endpoints.RefreshCookie.IsSecure(https).Should().BeTrue();
        Stratos.MediaServer.Endpoints.RefreshCookie.IsSecure(http).Should().BeFalse();
    }

    /// <summary>Verifies that forcing HTTPS makes the cookie Secure even when the proxy is not trusted and the request looks like HTTP.</summary>
    [Fact]
    public async Task SignIn_HttpsForced_SetsSecureCookieOnPlainHttp()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Configuration["Stratos:Security:RedirectToHttps"] = "true";
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true);

        // Assert
        SetCookieOf(response)!.ToLowerInvariant().Should().Contain("secure");
    }

    /// <summary>Verifies that a plain-HTTP request on a server without HTTPS gets a cookie without Secure (it would never come back otherwise).</summary>
    [Fact]
    public async Task SignIn_PlainHttp_SetsCookieWithoutSecure()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true);

        // Assert
        SetCookieOf(response)!.ToLowerInvariant().Should().NotContain("secure");
    }

    /// <summary>Verifies the cross-site refusal: a foreign Sec-Fetch-Site or Origin gets 403 and no cookie; the own origin passes.</summary>
    /// <param name="header">The header name.</param>
    /// <param name="value">The header value; <c>own</c> stands for the server's own origin.</param>
    /// <param name="expected">The expected status code.</param>
    [Theory]
    [InlineData("Sec-Fetch-Site", "cross-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "same-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "same-origin", HttpStatusCode.OK)]
    [InlineData("Origin", "https://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "own", HttpStatusCode.OK)]
    public async Task SignIn_CookieModeCrossSite_IsRefused(string header, string value, HttpStatusCode expected)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var sent = value == "own" ? running.Client.BaseAddress!.GetLeftPart(UriPartial.Authority) : value;

        // Act
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true, headers: new Dictionary<string, string> { [header] = sent });

        // Assert
        response.StatusCode.Should().Be(expected);
        if (expected == HttpStatusCode.Forbidden)
        {
            SetCookieOf(response).Should().BeNull();
        }
    }

    /// <summary>Verifies that the CORS policy never allows credentials, so a foreign page cannot send the cookie with a fetch.</summary>
    [Fact]
    public async Task Cors_DefaultPolicy_NeverSupportsCredentials()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Configuration["Stratos:Security:CorsAllowedOrigins:0"] = "https://tv.example.test";
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));

        // Act
        var cors = running.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>>().Value;
        var policy = cors.GetPolicy(cors.DefaultPolicyName);

        // Assert
        policy.Should().NotBeNull();
        policy!.SupportsCredentials.Should().BeFalse();
    }

    /// <summary>Verifies that sign-out with the web header and no valid access token ends the sign-in named by the cookie and deletes it.</summary>
    [Fact]
    public async Task SignOut_NoBearerButCookie_RevokesTheSignInAndClearsTheCookie()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var cookie = await SignInWebAsync(running);

        // Act
        using var signOut = await SendAsync(running, "/api/v1/auth/sign-out", new StringContent(string.Empty), web: true, cookie: cookie);
        using var after = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: cookie);

        // Assert
        signOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        IsDeleted(SetCookieOf(signOut)).Should().BeTrue();
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that sign-out without a bearer and without the web header stays a 401 and does not use the cookie.</summary>
    [Fact]
    public async Task SignOut_NoBearerNoHeader_IsUnauthorizedAndLeavesTheSignIn()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var cookie = await SignInWebAsync(running);

        // Act
        using var signOut = await SendAsync(running, "/api/v1/auth/sign-out", new StringContent(string.Empty), web: false, cookie: cookie);
        using var refresh = await SendAsync(running, "/api/v1/auth/refresh", JsonContent.Create(new RefreshRequest(), options: StratosJson.Options), web: true, cookie: cookie);

        // Assert
        signOut.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that cookie plus header on the administration port gets a 404 and no Set-Cookie (D-37).</summary>
    [Fact]
    public async Task Refresh_CookieAndHeaderOnTheAdminPort_Is404WithoutSetCookie()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host, new ManualTimeProvider(_start));
        var cookie = await SignInWebAsync(running);
        var adminPort = running.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Stratos.MediaServer.AdminListener.AdminListenerOptions>>().Value.HttpPort;
        using var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new UriBuilder(running.Client.BaseAddress!) { Port = adminPort }.Uri };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh") { Content = JsonContent.Create(new RefreshRequest(), options: StratosJson.Options) };
        request.Headers.Add("X-Stratos-Client", "web");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");

        // Act
        using var response = await client.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        SetCookieOf(response).Should().BeNull();
    }

    private static SignInRequest NewSignIn() =>
        new(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Phone browser", "Stratos Media Player", "0.1.0"));

    private static async Task<RunningHost> StartAsync(TestHost host, TimeProvider clock)
    {
        host.Builder.Services.AddSingleton(clock);
        var running = await host.StartAsync(app => app.MapGet("/test/signed-in", () => Results.Ok()).RequireAuthorization(), Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        var setup = new SetupAdminRequest(Email, Password, "Ana", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "hr");
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setup, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        return running;
    }

    // The shared test client keeps its own cookie jar and would send the newest cookie; a browser's jar is simulated by hand here.
    private static HttpClient Plain(RunningHost running) =>
        new(new HttpClientHandler { UseCookies = false }) { BaseAddress = running.Client.BaseAddress };

    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, string path, HttpContent body, bool web, string? cookie = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        using var client = Plain(running);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = body };
        if (web)
        {
            request.Headers.Add("X-Stratos-Client", "web");
        }

        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.Add(name, value);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task<string> SignInWebAsync(RunningHost running)
    {
        using var response = await SendAsync(running, "/api/v1/auth/sign-in", JsonContent.Create(NewSignIn(), options: StratosJson.Options), web: true);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return ValueOf(SetCookieOf(response)!);
    }

    private static string? SetCookieOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.FirstOrDefault(v => v.StartsWith(CookieName + "=", StringComparison.Ordinal)) : null;

    private static string ValueOf(string setCookie) => setCookie[(CookieName.Length + 1)..].Split(';')[0];

    private static bool IsDeleted(string? setCookie) => setCookie is not null && ValueOf(setCookie).Length == 0;
}
