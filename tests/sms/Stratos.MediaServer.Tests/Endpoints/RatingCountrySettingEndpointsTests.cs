// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Endpoints;

/// <summary>Verifies the server-admin rating-country setting endpoint.</summary>
public sealed class RatingCountrySettingEndpointsTests
{
    private const string Path = "/api/v1/system/settings/rating-country";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies unset, set, normalized, and cleared rating-country values through the endpoint.</summary>
    [Fact]
    public async Task Admin_RatingCountrySetting_ReadSetAndClear()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:Scanners:TarpitSeconds=0");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        var unset = await running.Client.GetFromJsonAsync<RatingCountrySettingDto>(Path, StratosJson.Options, Ct);
        using var set = await running.Client.PutAsJsonAsync(Path, new RatingCountrySettingDto("de"), StratosJson.Options, Ct);
        var setResult = await set.Content.ReadFromJsonAsync<RatingCountrySettingDto>(StratosJson.Options, Ct);
        var current = await running.Client.GetFromJsonAsync<RatingCountrySettingDto>(Path, StratosJson.Options, Ct);
        using var clear = await running.Client.PutAsJsonAsync(Path, new RatingCountrySettingDto(null), StratosJson.Options, Ct);
        var clearBody = await clear.Content.ReadAsStringAsync(Ct);

        // Assert
        unset.Should().Be(new RatingCountrySettingDto(null));
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        setResult.Should().Be(new RatingCountrySettingDto("DE"));
        current.Should().Be(new RatingCountrySettingDto("DE"));
        clear.StatusCode.Should().Be(HttpStatusCode.OK);
        clearBody.Should().NotContain("country");
    }

    /// <summary>Verifies malformed country codes are rejected without changing the stored setting.</summary>
    [Theory]
    [InlineData("D3")]
    [InlineData("USA")]
    [InlineData("")]
    public async Task Admin_RatingCountrySetting_InvalidCountryIsRefused(string country)
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:Scanners:TarpitSeconds=0");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        using var refused = await running.Client.PutAsJsonAsync(Path, new RatingCountrySettingDto(country), StratosJson.Options, Ct);
        var current = await running.Client.GetFromJsonAsync<RatingCountrySettingDto>(Path, StratosJson.Options, Ct);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        current.Should().Be(new RatingCountrySettingDto(null));
    }

    /// <summary>Verifies that an unauthenticated caller cannot read the server rating-country setting.</summary>
    [Fact]
    public async Task Get_RatingCountrySettingWithoutSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Security:Scanners:TarpitSeconds=0");
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var response = await running.Client.GetAsync(Path, Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
