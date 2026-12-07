// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Apps;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Apps;

/// <summary>Tests for <c>GET /api/v1/apps</c>, the Apps section (APPS-01), and its switch.</summary>
public sealed class AppEndpointsTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the Apps section is off by default, as in v1 deployments: the route does not exist.</summary>
    [Fact]
    public async Task GetApps_SwitchOff_AnswersNotFound()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/apps", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that with the switch on, a signed-in profile gets an empty list (nothing is installed) and nothing without a token.</summary>
    [Fact]
    public async Task GetApps_SwitchOn_AnswersAnEmptyList()
    {
        // Arrange
        using var host = TestHost.Create("--Apps:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        using var anonymous = await running.Client.GetAsync("/api/v1/apps", Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/apps", Cancel);
        var apps = await response.Content.ReadFromJsonAsync<IReadOnlyList<AppDto>>(StratosJson.Options, Cancel);

        // Assert
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        apps.Should().BeEmpty();
    }
}
