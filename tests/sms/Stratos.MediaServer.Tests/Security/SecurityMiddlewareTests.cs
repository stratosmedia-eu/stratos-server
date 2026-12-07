// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Tests.Security;

/// <summary>
/// Tests for the security middleware (HOST-05): response headers, CORS from configuration, HSTS and the HTTPS
/// redirect, the <c>auth</c> rate-limit policy, and the validation of its settings.
/// </summary>
public sealed class SecurityMiddlewareTests
{
    private const string InfoPath = "/api/v1/system/info";
    private const string LimitedPath = "/test/limited";
    private const string Origin = "https://tv.example.org";

    /// <summary>Verifies that every response carries <c>nosniff</c>, a no-referrer policy, and the framing ban (NET1-04).</summary>
    [Fact]
    public async Task Response_AnyRequest_HasBasicSecurityHeaders()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync(InfoPath, TestContext.Current.CancellationToken);

        // Assert
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("Content-Security-Policy").Should().Equal("frame-ancestors 'none'");
        response.Headers.GetValues("Cross-Origin-Opener-Policy").Should().Equal("same-origin");
    }

    /// <summary>Verifies that with no origins configured (the default) a cross-origin request gets no CORS permission.</summary>
    [Fact]
    public async Task Cors_NothingConfigured_AllowsNoOrigin()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, InfoPath);
        request.Headers.Add("Origin", Origin);

        // Act
        var response = await running.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    /// <summary>Verifies that a configured origin is allowed, for a normal request and for a preflight, and another origin is not.</summary>
    [Fact]
    public async Task Cors_OriginConfigured_AllowsOnlyThatOrigin()
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:Security:CorsAllowedOrigins:0={Origin}");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        using var allowed = new HttpRequestMessage(HttpMethod.Get, InfoPath);
        allowed.Headers.Add("Origin", Origin);
        using var other = new HttpRequestMessage(HttpMethod.Get, InfoPath);
        other.Headers.Add("Origin", "https://evil.example.com");
        using var preflight = new HttpRequestMessage(HttpMethod.Options, InfoPath);
        preflight.Headers.Add("Origin", Origin);
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization");

        // Act
        var allowedResponse = await running.Client.SendAsync(allowed, TestContext.Current.CancellationToken);
        var otherResponse = await running.Client.SendAsync(other, TestContext.Current.CancellationToken);
        var preflightResponse = await running.Client.SendAsync(preflight, TestContext.Current.CancellationToken);

        // Assert
        allowedResponse.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(Origin);
        otherResponse.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        preflightResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        preflightResponse.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(Origin);
    }

    /// <summary>Verifies that wildcard, path, and non-origin entries stop the build of the host with a message that names the setting.</summary>
    /// <param name="value">The configured origin.</param>
    [Theory]
    [InlineData("*")]
    [InlineData("https://tv.example.org/app")]
    [InlineData("https://tv.example.org/")]
    [InlineData("tv.example.org")]
    [InlineData("ftp://tv.example.org")]
    public void Build_InvalidCorsOrigin_Fails(string value)
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:Security:CorsAllowedOrigins:0={value}");

        // Act
        var act = () => host.Build();

        // Assert
        act.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain("Stratos:Security:CorsAllowedOrigins");
    }

    /// <summary>Verifies the rate limit: a caller behind a proxy is limited per client, and the 429 carries Retry-After and Problem Details.</summary>
    [Fact]
    public async Task RateLimit_ForwardedClientOverTheLimit_GetsProblemDetails429()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=3");
        await using var running = await host.StartAsync(MapLimited, TestContext.Current.CancellationToken);

        // Act
        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await GetLimitedAsync(running.Client, "203.0.113.7");
            statuses.Add(last.StatusCode);
        }

        // Assert
        statuses.Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests);
        last!.Headers.GetValues("Retry-After").Single().Should().MatchRegex("^[0-9]+$");
        last.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = (await last.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken))!;
        problem["type"]!.GetValue<string>().Should().Be(ProblemTypes.RateLimited);
        problem["status"]!.GetValue<int>().Should().Be(429);
    }

    /// <summary>Verifies that a plain local caller, which did not come through a proxy, is not limited.</summary>
    [Fact]
    public async Task RateLimit_LocalCallerWithoutProxyHeader_IsNotLimited()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=2");
        await using var running = await host.StartAsync(MapLimited, TestContext.Current.CancellationToken);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await running.Client.GetAsync(LimitedPath, TestContext.Current.CancellationToken)).StatusCode);
        }

        // Assert
        statuses.Should().AllBeEquivalentTo(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that the limit counts each caller apart: the header changes the partition only through the
    /// connection's address, so many values of the header from one connection still share one limit (a client
    /// cannot dodge the limit by inventing forwarded-for values).
    /// </summary>
    [Fact]
    public async Task RateLimit_ChangingTheForwardedHeader_DoesNotResetTheLimit()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=2");
        await using var running = await host.StartAsync(MapLimited, TestContext.Current.CancellationToken);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await GetLimitedAsync(running.Client, $"203.0.113.{i + 1}")).StatusCode);
        }

        // Assert
        statuses.Should().Equal(HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests);
    }

    /// <summary>Verifies that a limit below one request per minute stops the build of the host.</summary>
    [Fact]
    public void Build_ZeroPermit_Fails()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=0");

        // Act
        var act = () => host.Build();

        // Assert
        act.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain("AuthPermitPerMinute");
    }

    /// <summary>
    /// Verifies the HSTS rule (D-40, SECFIX-02): HSTS is on whenever the server itself serves HTTPS (with or without the
    /// redirect), only on HTTPS responses, and never for a loopback name.
    /// </summary>
    /// <param name="redirect">The value of <c>Stratos:Security:RedirectToHttps</c>.</param>
    /// <param name="hostName">The <c>Host</c> header of the HTTPS request.</param>
    /// <param name="expected">Whether the HTTPS response carries the header.</param>
    [Theory]
    [InlineData(false, "nas.test", true)]
    [InlineData(true, "nas.test", true)]
    [InlineData(true, "localhost", false)]
    public async Task Hsts_HttpsResponse_WhenServerServesHttpsAndNotForLoopback(bool redirect, string hostName, bool expected)
    {
        // Arrange
        using var certificate = new TemporaryCertificate();
        using var host = TestHost.Create([.. certificate.Arguments("https://127.0.0.1:0", "http://127.0.0.1:0"), $"--Stratos:Security:RedirectToHttps={redirect}"]);
        using var app = host.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var https = CreateClient(app, Uri.UriSchemeHttps);
        using var request = new HttpRequestMessage(HttpMethod.Get, InfoPath);
        request.Headers.Host = hostName;

        // Act
        var secure = await https.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        secure.Headers.Contains("Strict-Transport-Security").Should().Be(expected);
        if (expected)
        {
            secure.Headers.GetValues("Strict-Transport-Security").Single().Should().Be("max-age=15552000");
        }

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Verifies that plain HTTP keeps working next to HTTPS by default, and is redirected when the setting asks for it.</summary>
    /// <param name="redirect">The value of <c>Stratos:Security:RedirectToHttps</c>.</param>
    /// <param name="expected">The status code a plain HTTP request gets.</param>
    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.TemporaryRedirect)]
    public async Task Redirect_PlainHttpNextToHttps_FollowsTheSetting(bool redirect, HttpStatusCode expected)
    {
        // Arrange
        using var certificate = new TemporaryCertificate();
        using var host = TestHost.Create([.. certificate.Arguments("https://127.0.0.1:0", "http://127.0.0.1:0"), $"--Stratos:Security:RedirectToHttps={redirect}"]);
        using var app = host.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var http = CreateClient(app, Uri.UriSchemeHttp);

        // Act
        var response = await http.GetAsync(InfoPath, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(expected);
        if (redirect)
        {
            response.Headers.Location!.Scheme.Should().Be(Uri.UriSchemeHttps);
            response.Headers.Location.AbsolutePath.Should().Be(InfoPath);
        }

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    private static void MapLimited(WebApplication app) =>
        app.MapGet(LimitedPath, () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Auth);

    private static async Task<HttpResponseMessage> GetLimitedAsync(HttpClient client, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LimitedPath);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static HttpClient CreateClient(WebApplication app, string scheme)
    {
        // Not the administration port, which the test host adds as the last plain-HTTP address (D-37).
        var adminAddress = app.Urls.Last();
        var address = app.Urls.Single(url => url.StartsWith(scheme + "://", StringComparison.Ordinal) && url != adminAddress);
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        return new HttpClient(handler) { BaseAddress = new Uri(address) };
    }

    /// <summary>A throw-away certificate in a PFX file, for the HTTPS listener of a test.</summary>
    private sealed class TemporaryCertificate : IDisposable
    {
        private const string Password = "test";

        // Each certificate gets a folder of its own: Kestrel watches the certificate's folder, and a change there
        // from another test while a server starts can deadlock Kestrel's certificate watcher (seen 2026-10-17).
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "stratos-tests", $"cert-{Guid.CreateVersion7():N}");

        public TemporaryCertificate()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(names.Build());
            using var certificate = request.CreateSelfSigned(TimeProvider.System.GetUtcNow().AddMinutes(-5), TimeProvider.System.GetUtcNow().AddDays(1));
            Directory.CreateDirectory(_folder);
            File.WriteAllBytes(PfxPath, certificate.Export(X509ContentType.Pfx, Password));
        }

        private string PfxPath => Path.Combine(_folder, "server.pfx");

        public string[] Arguments(params string[] urls) =>
        [
            $"--urls={string.Join(';', urls)}",
            $"--Kestrel:Certificates:Default:Path={PfxPath}",
            $"--Kestrel:Certificates:Default:Password={Password}",
        ];

        public void Dispose() => Directory.Delete(_folder, recursive: true);
    }
}
