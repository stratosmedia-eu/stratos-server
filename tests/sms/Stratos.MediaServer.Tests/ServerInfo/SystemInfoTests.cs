// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Stratos.MediaServer.ServerInfo;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.ServerInfo;

/// <summary>Tests <c>GET /api/v1/system/info</c>.</summary>
public sealed class SystemInfoTests
{
    /// <summary>
    /// Verifies that the endpoint is public and returns the server's id, name, and the version MinVer gave the build
    /// (REL-03), a SemVer string without the <c>+commit</c> build metadata.
    /// </summary>
    [Fact]
    public async Task GetInfo_NoSignIn_ReturnsTheServerInfo()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:ServerName=Living Room");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/api/v1/system/info", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await response.Content.ReadFromJsonAsync<ServerInfoDto>(TestContext.Current.CancellationToken);
        info!.Id.Should().NotBeEmpty();
        info.Name.Should().Be("Living Room");
        var built = typeof(ServerDescription).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        info.Version.Should().Be(built.Split('+')[0]);
        info.Version.Should().MatchRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$");
    }

    /// <summary>Verifies that the server id stays the same across a restart on the same data directory.</summary>
    [Fact]
    public async Task GetInfo_AfterRestart_KeepsTheServerId()
    {
        // Arrange
        using var first = TestHost.Create();
        Guid firstId;
        await using (var running = await first.StartAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            firstId = (await running.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", TestContext.Current.CancellationToken))!.Id;
        }

        using var second = TestHost.Create($"--Stratos:DataDir={first.DataDir}");

        // Act
        await using var restarted = await second.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var secondId = (await restarted.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", TestContext.Current.CancellationToken))!.Id;

        // Assert
        secondId.Should().Be(firstId);
    }
}
