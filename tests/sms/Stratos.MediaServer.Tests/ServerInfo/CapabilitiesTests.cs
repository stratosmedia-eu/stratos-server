// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Stratos.MediaServer.ServerInfo;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.ServerInfo;

/// <summary>Tests <c>GET /api/v1/system/capabilities</c> and the rule that every feature switch has a capability (PRAC-01).</summary>
public sealed class CapabilitiesTests
{
    /// <summary>Verifies that a server with the default configuration lists exactly the always-on capabilities, without sign-in.</summary>
    [Fact]
    public async Task Get_DefaultConfigurationWithoutSignIn_ListsTheAlwaysOnCapabilities()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var document = await running.Client.GetFromJsonAsync<CapabilitiesDto>(
            "/api/v1/system/capabilities", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        document!.Capabilities.Should().Equal(CapabilityNames.AccountsOwner, CapabilityNames.AdminDashboard, CapabilityNames.AuthDevice, CapabilityNames.HlsFmp4, CapabilityNames.PlaybackQualityOptions, CapabilityNames.SubtitlesWebVtt, CapabilityNames.Trickplay);
    }

    /// <summary>Verifies that switching Apps and Orbit on adds their capabilities, in name order.</summary>
    [Fact]
    public async Task Get_AppsAndOrbitEnabled_AddsTheirCapabilitiesSorted()
    {
        // Arrange
        using var host = TestHost.Create("--Apps:Enabled=true", "--Orbit:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var document = await running.Client.GetFromJsonAsync<CapabilitiesDto>(
            "/api/v1/system/capabilities", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        document!.Capabilities.Should().Equal(
            CapabilityNames.AccountsOwner, CapabilityNames.AdminDashboard, CapabilityNames.Apps, CapabilityNames.AuthDevice, CapabilityNames.HlsFmp4, CapabilityNames.PlaybackQualityOptions, CapabilityNames.Store, CapabilityNames.SubtitlesWebVtt, CapabilityNames.Trickplay);
    }

    /// <summary>Verifies the JSON shape clients read: one camelCase property holding a list of strings.</summary>
    [Fact]
    public async Task Get_Always_ReturnsACamelCaseListOfNames()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var json = await running.Client.GetStringAsync("/api/v1/system/capabilities", TestContext.Current.CancellationToken);

        // Assert
        using var document = JsonDocument.Parse(json);
        document.RootElement.EnumerateObject().Select(property => property.Name).Should().Equal("capabilities");
        document.RootElement.GetProperty("capabilities").EnumerateArray().Should().OnlyContain(name => name.ValueKind == JsonValueKind.String);
    }

    /// <summary>
    /// Verifies that every feature switch of the server and its built-in plugins (an options class with a <c>bool</c>
    /// property named <c>Enabled</c> or ending in <c>Enabled</c>) is classified in <see cref="CapabilitiesQuery.FeatureFlags"/>:
    /// a new switch fails here until someone names its capability or marks it as one clients cannot notice.
    /// </summary>
    [Fact]
    public void FeatureFlags_EverySwitchInTheServer_IsClassified()
    {
        // Arrange
        var assemblies = typeof(CapabilitiesQuery).Assembly.GetReferencedAssemblies()
            .Where(name => name.Name!.StartsWith("Stratos.", StringComparison.Ordinal))
            .Select(Assembly.Load)
            .Append(typeof(CapabilitiesQuery).Assembly);

        // Act
        var switches = assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.EndsWith("Options", StringComparison.Ordinal))
            .Where(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Any(property => property.PropertyType == typeof(bool) && property.Name.EndsWith("Enabled", StringComparison.Ordinal)))
            .ToArray();

        // Assert
        switches.Should().NotBeEmpty();
        switches.Should().BeSubsetOf(CapabilitiesQuery.FeatureFlags.Keys);
    }

    /// <summary>Verifies that every name the server can return is one of the published names, and each published name is used.</summary>
    [Fact]
    public void CapabilityNames_AlwaysOnAndSwitched_MatchThePublishedList()
    {
        // Arrange
        var published = typeof(CapabilityNames).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        // Act
        var used = CapabilitiesQuery.Always.Concat(CapabilitiesQuery.FeatureFlags.Values.OfType<string>()).ToArray();

        // Assert
        used.Should().OnlyHaveUniqueItems().And.BeEquivalentTo(published);
    }
}
