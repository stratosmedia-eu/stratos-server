// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// Tests the Account and Sign-in route names (REN-04, DECISIONS.md D-36): the new paths answer, the old ones are gone
/// without an alias, and the Jellyfin-compatible routes keep Jellyfin's names (D-04).
/// </summary>
public sealed class RenamedRoutesTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the old native paths are removed, not aliased: each one answers 404.</summary>
    /// <param name="method">The HTTP method of the old route.</param>
    /// <param name="path">The old path.</param>
    [Theory]
    [InlineData("POST", "/api/v1/auth/login")]
    [InlineData("POST", "/api/v1/auth/logout")]
    [InlineData("GET", "/api/v1/users/me")]
    [InlineData("POST", "/api/v1/users/me/profiles")]
    [InlineData("POST", "/api/v1/users/me/progress")]
    [InlineData("GET", "/api/v1/users/me/continue")]
    [InlineData("GET", "/api/v1/users/me/next-up")]
    [InlineData("GET", "/api/v1/users/me/home")]
    public async Task OldPath_SignedIn_Returns404(string method, string path)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
        {
            request.Content = JsonContent.Create(new { }, options: StratosJson.Options);
        }

        using var response = await running.Client.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies that <c>GET /api/v1/accounts/me</c> reaches the caller's own account and is not taken for the
    /// server-admin route <c>/accounts/{id}</c>.
    /// </summary>
    [Fact]
    public async Task GetMe_NewPath_ReturnsTheSignedInAccount()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);

        // Act
        var me = await running.Client.GetFromJsonAsync<AccountDto>("/api/v1/accounts/me", StratosJson.Options, Cancel);

        // Assert
        me!.Id.Should().Be(tokens.AccountId);
    }

    /// <summary>
    /// Verifies the route table: the native API has the D-36 paths and none of the old ones, and the
    /// Jellyfin-compatible user, session and sign-in routes are exactly the ones Jellyfin's clients call.
    /// </summary>
    [Fact]
    public async Task RouteTable_AfterRename_HasNewNativeNamesAndJellyfinNames()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        var routes = running.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        routes.Should().Contain(["/api/v1/auth/sign-in", "/api/v1/auth/sign-out", "/api/v1/accounts/me", "/api/v1/accounts/me/continue", "/api/v1/accounts/me/progress"]);
        routes.Should().NotContain(route =>
            route.StartsWith("/api/v1/users", StringComparison.Ordinal)
            || route == "/api/v1/auth/login"
            || route == "/api/v1/auth/logout");
        routes.Where(route => route.StartsWith("/Users", StringComparison.Ordinal) || route.StartsWith("/Sessions", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Should().Equal(
                "/Sessions",
                "/Sessions/Capabilities",
                "/Sessions/Capabilities/Full",
                "/Sessions/Logout",
                "/Sessions/Playing",
                "/Sessions/Playing/Ping",
                "/Sessions/Playing/Progress",
                "/Sessions/Playing/Stopped",
                "/Users",
                "/Users/AuthenticateByName",
                "/Users/Me",
                "/Users/Public",
                "/Users/{userId:guid}",
                "/Users/{userId:guid}/FavoriteItems/{itemId:guid}",
                "/Users/{userId:guid}/Images/{imageType}",
                "/Users/{userId:guid}/Items",
                "/Users/{userId:guid}/Items/Latest",
                "/Users/{userId:guid}/Items/Resume",
                "/Users/{userId:guid}/Items/{itemId:guid}",
                "/Users/{userId:guid}/Items/{itemId:guid}/Intros",
                "/Users/{userId:guid}/Items/{itemId:guid}/LocalTrailers",
                "/Users/{userId:guid}/Items/{itemId:guid}/Rating",
                "/Users/{userId:guid}/Items/{itemId:guid}/SpecialFeatures",
                "/Users/{userId:guid}/Items/{itemId:guid}/UserData",
                "/Users/{userId:guid}/PlayedItems/{itemId:guid}");
    }
}
