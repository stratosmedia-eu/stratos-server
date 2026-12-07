// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Security;

/// <summary>Tests for fixes from SECURITY-CHECK-R1 (SECFIX-03: sign-out limit, SECFIX-04: media types of request bodies).</summary>
public sealed class SecurityFixTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a remote caller who keeps signing out hits the auth rate limit (429 with Retry-After).</summary>
    [Fact]
    public async Task Logout_RemoteCallerOverTheLimit_Gets429()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:AuthPermitPerMinute=3", "--Stratos:Security:RemoteAuthPermitPerMinute=3");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);

        // Act
        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage? last = null;
        for (var i = 0; i < 6; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sign-out");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            request.Headers.Add("X-Forwarded-For", "203.0.113.9");
            last?.Dispose();
            last = await running.Client.SendAsync(request, Cancel);
            statuses.Add(last.StatusCode);
        }

        // Assert
        statuses.Should().Contain(HttpStatusCode.TooManyRequests);
        last!.Headers.Contains("Retry-After").Should().BeTrue();
    }

    /// <summary>Verifies that a normal sign-out from the local machine still returns 204.</summary>
    [Fact]
    public async Task Logout_LocalCaller_Returns204()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.PostAsync("/api/v1/auth/sign-out", null, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>Verifies that a JSON route refuses another media type with 415 and Problem Details.</summary>
    /// <param name="mediaType">The wrong media type.</param>
    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task JsonRoute_WrongMediaType_Returns415ProblemDetails(string mediaType)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var content = new StringContent("{\"email\":\"a@b.test\"}", Encoding.UTF8, mediaType);

        // Act
        using var response = await running.Client.PostAsync("/api/v1/auth/sign-in", content, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
