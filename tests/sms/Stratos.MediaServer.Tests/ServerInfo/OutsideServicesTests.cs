// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.ServerInfo;

/// <summary>Tests <c>GET /api/v1/system/outside-services</c> (D-25).</summary>
public sealed class OutsideServicesTests
{
    /// <summary>Verifies that an admin sees the host's own outside service, the Orbit store, switched off by default, with its host.</summary>
    [Fact]
    public async Task Get_ServerAdmin_ListsOrbitSwitchedOffByDefault()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var services = await running.Client.GetFromJsonAsync<IReadOnlyList<OutsideServiceDto>>(
            "/api/v1/system/outside-services", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        services.Should().ContainSingle(service => service.Key == "orbit").Which.Should().BeEquivalentTo(
            new OutsideServiceDto("orbit", "Orbit", false, ["orbit.stratosmedia.eu"])
            { PurposeKey = "catalog.orbit", Purpose = "Reads the Orbit catalog when you browse the store for plugins and themes." });
    }

    /// <summary>Verifies that switching Orbit on in the configuration shows it as switched on.</summary>
    [Fact]
    public async Task Get_OrbitEnabled_ShowsItSwitchedOn()
    {
        // Arrange
        using var host = TestHost.Create("--Orbit:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var services = await running.Client.GetFromJsonAsync<IReadOnlyList<OutsideServiceDto>>(
            "/api/v1/system/outside-services", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        services.Should().ContainSingle(service => service.Key == "orbit").Which.Enabled.Should().BeTrue();
    }

    /// <summary>Verifies that the list is for server admins: no token is refused.</summary>
    [Fact]
    public async Task Get_NoSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/api/v1/system/outside-services", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
