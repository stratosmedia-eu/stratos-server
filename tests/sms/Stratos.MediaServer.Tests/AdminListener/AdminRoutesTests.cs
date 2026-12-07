// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Server;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.AdminListener;

/// <summary>
/// Tests which routes moved to the administration port (ADMNET-01b, DECISIONS.md D-37): every server-admin route, and
/// nothing a profile or an account admin does for its own household.
/// </summary>
public sealed class AdminRoutesTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the route table: a route is on the administration port exactly when it needs a server admin, so a new
    /// server-admin route cannot be left on the media port by mistake.
    /// </summary>
    [Fact]
    public async Task RouteTable_ServerAdminRoutes_AreExactlyTheAdminListenerRoutes()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        var endpoints = running.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        var serverAdmin = endpoints.Where(NeedsServerAdmin).Select(Describe).Order(StringComparer.Ordinal).ToArray();
        var onAdminPort = endpoints.Where(each => each.Metadata.GetMetadata<AdminRouteMetadata>() is not null).Select(Describe).Order(StringComparer.Ordinal).ToArray();

        // Assert
        serverAdmin.Should().NotBeEmpty();
        onAdminPort.Should().Equal(serverAdmin);
        onAdminPort.Should().Contain(["GET /api/v1/accounts/", "POST /api/v1/libraries/", "GET /api/v1/system/jobs", "GET /api/v1/system/ratings/unrated", "POST /api/v1/system/ratings/backfill", "POST /api/v1/invites/", "GET /api/v1/system/status/settings", "GET /api/v1/system/resources", "GET /api/v1/system/bandwidth", "GET /api/v1/system/activity/history", "GET /api/v1/system/activity/top", "GET /api/v1/system/transcoding", "POST /api/v1/system/transcoding/probe"]);
    }

    /// <summary>Verifies that server-admin routes answer 404 on the media port and work on the administration port.</summary>
    /// <param name="path">A server-admin route that answers a GET.</param>
    [Theory]
    [InlineData("/api/v1/accounts")]
    [InlineData("/api/v1/plugins")]
    [InlineData("/api/v1/system/jobs")]
    [InlineData("/api/v1/system/ratings/unrated")]
    [InlineData("/api/v1/system/status/settings")]
    [InlineData("/api/v1/invites")]
    public async Task ServerAdminRoute_MediaPortAndAdminPort_404ThenOk(string path)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var media = Client(running.Client.BaseAddress!, tokens.AccessToken);
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        using var onMedia = await media.GetAsync(path, Cancel);
        using var onAdmin = await admin.GetAsync(path, Cancel);

        // Assert
        onMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        onAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that the status switches are returned on the administration listener as a read-only DTO.</summary>
    [Fact]
    public async Task StatusSettings_AdminGetsTheConfiguredSwitches()
    {
        // Arrange
        using var host = TestHost.Create("--Status:HomeNetworkCountsEnabled=false", "--Status:RemoteAccessEnabled=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        using var response = await admin.GetAsync("/api/v1/system/status/settings", Cancel);
        var settings = await response.Content.ReadFromJsonAsync<StatusSettingsDto>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        settings.Should().Be(new StatusSettingsDto(false, true));
    }

    /// <summary>Verifies the on-demand rating backfill is accepted only on the administration listener.</summary>
    [Fact]
    public async Task RatingBackfill_AdminListener_QueuesAndAcceptsTheRequest()
    {
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var media = Client(running.Client.BaseAddress!, tokens.AccessToken);
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        using var onMedia = await media.PostAsync("/api/v1/system/ratings/backfill", content: null, Cancel);
        using var onAdmin = await admin.PostAsync("/api/v1/system/ratings/backfill", content: null, Cancel);

        onMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        onAdmin.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    /// <summary>Verifies that what a profile does for itself, sign-in and the public routes stay on the media port.</summary>
    /// <param name="path">A route that stays.</param>
    [Theory]
    [InlineData("/api/v1/accounts/me")]
    [InlineData("/api/v1/libraries")]
    [InlineData("/api/v1/system/info")]
    public async Task SelfServiceRoute_MediaPort_StaysThere(string path)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        using var media = Client(running.Client.BaseAddress!, tokens.AccessToken);

        // Act
        using var response = await media.GetAsync(path, Cancel);

        // Assert
        response.StatusCode.Should().NotBe(HttpStatusCode.NotFound);
    }

    private static HttpClient Client(Uri address, string accessToken)
    {
        var client = new HttpClient { BaseAddress = address };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static bool NeedsServerAdmin(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(each => each.Policy == AuthPolicies.ServerAdmin);

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(',', endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText}";
}
