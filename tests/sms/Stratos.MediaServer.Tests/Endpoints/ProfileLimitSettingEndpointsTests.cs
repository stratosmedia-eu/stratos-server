// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Endpoints;

/// <summary>Verifies the server-admin profile-limit setting endpoint (GAPS #44).</summary>
public sealed class ProfileLimitSettingEndpointsTests
{
    private const string Path = "/api/v1/system/settings/profile-limit";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies the default, a changed value, and that an out-of-range value is refused and changes nothing.</summary>
    [Fact]
    public async Task Admin_ProfileLimit_DefaultSetAndRefused()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:Scanners:TarpitSeconds=0");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        var initial = await running.Client.GetFromJsonAsync<ProfileLimitSettingDto>(Path, StratosJson.Options, Ct);
        using var set = await running.Client.PutAsJsonAsync(Path, new ProfileLimitSettingDto(8), StratosJson.Options, Ct);
        using var refused = await running.Client.PutAsJsonAsync(Path, new ProfileLimitSettingDto(0), StratosJson.Options, Ct);
        var current = await running.Client.GetFromJsonAsync<ProfileLimitSettingDto>(Path, StratosJson.Options, Ct);

        // Assert
        initial.Should().Be(new ProfileLimitSettingDto(20));
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        current.Should().Be(new ProfileLimitSettingDto(8));
    }
}
