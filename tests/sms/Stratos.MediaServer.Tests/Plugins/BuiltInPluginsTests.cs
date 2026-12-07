// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests the server as it ships: with the built-in plugin list, not a fake one.</summary>
public sealed class BuiltInPluginsTests
{
    /// <summary>Verifies that a server started with no plugin configuration lists the Video plugin as enabled (milestone M0).</summary>
    [Fact]
    public async Task GetPlugins_DefaultServer_ListsVideoAsEnabled()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>(
            "/api/v1/plugins", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        plugins.Should().ContainSingle(plugin => plugin.Id == "video").Which.Should().BeEquivalentTo(
            new PluginDto("video", "Video", "0.1.0", PluginKind.DomainProvider, PluginState.Enabled, [], MediaType.Video));
    }

    /// <summary>Verifies that the Video plugin can be switched off in the configuration but is still listed.</summary>
    [Fact]
    public async Task GetPlugins_VideoDisabled_ListsVideoAsDisabled()
    {
        // Arrange
        using var host = TestHost.Create("--Plugins:video:Enabled=false");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>(
            "/api/v1/plugins", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        plugins.Should().ContainSingle(plugin => plugin.Id == "video").Which.State.Should().Be(PluginState.Disabled);
    }
}
