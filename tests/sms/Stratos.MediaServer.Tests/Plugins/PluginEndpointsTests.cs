// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Stratos.Core.Plugins;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests for <c>GET /api/v1/plugins</c>.</summary>
public sealed class PluginEndpointsTests
{
    /// <summary>Verifies that the list names every plugin with its state, version, kind, and media type, ordered by identifier.</summary>
    [Fact]
    public async Task GetPlugins_SeveralPlugins_ListsThemWithTheirState()
    {
        // Arrange
        using var host = TestHost.Create(
            [new FakePlugin("video"), new FakePlugin("subtitles", PluginKind.Extension), new FakePlugin("music", mediaType: MediaType.Music)],
            "--Plugins:music:Enabled=false");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>(
            "/api/v1/plugins", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        plugins.Should().BeEquivalentTo(
            [
                new PluginDto("music", "Fake music", "1.2.3", PluginKind.DomainProvider, PluginState.Disabled, [], MediaType.Music),
                new PluginDto("subtitles", "Fake subtitles", "1.2.3", PluginKind.Extension, PluginState.Enabled, []),
                new PluginDto("video", "Fake video", "1.2.3", PluginKind.DomainProvider, PluginState.Enabled, [], MediaType.Video),
            ],
            options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that a server without plugins answers with an empty list, not an error.</summary>
    [Fact]
    public async Task GetPlugins_NoPlugins_ReturnsAnEmptyList()
    {
        // Arrange
        using var host = TestHost.Create(Array.Empty<Stratos.Plugin.Abstractions.IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var json = await running.Client.GetStringAsync("/api/v1/plugins", TestContext.Current.CancellationToken);

        // Assert
        json.Should().Be("[]");
    }

    /// <summary>
    /// Verifies that failing and quarantined extensions appear under the plugin whose assembly holds them
    /// (PLGH-03.2), and extensions of an unknown assembly under none.
    /// </summary>
    [Fact]
    public async Task GetPlugins_ExtensionsUnhealthy_ShowsThemUnderTheirPlugin()
    {
        // Arrange
        var quarantinedAt = new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero);
        var quarantine = Substitute.For<IExtensionQuarantine>();
        quarantine.GetUnhealthy().Returns(
        [
            new ExtensionHealth(typeof(FakePlugin.Scanner), CircuitState.HalfOpen, 6, ExtensionFailureKind.Timeout, quarantinedAt, quarantinedAt.AddMinutes(5)),
            new ExtensionHealth(typeof(FakePlugin.Enricher), CircuitState.Open, 5, ExtensionFailureKind.Exception, quarantinedAt, quarantinedAt.AddMinutes(5)),
            new ExtensionHealth(typeof(FakePlugin), CircuitState.Closed, 2, ExtensionFailureKind.Exception, null, null),
            new ExtensionHealth(typeof(string), CircuitState.Open, 5, ExtensionFailureKind.Exception, quarantinedAt, quarantinedAt.AddMinutes(5)),
        ]);
        using var host = TestHost.Create([new FakePlugin("video")]);
        host.Builder.Services.AddSingleton(quarantine);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>(
            "/api/v1/plugins", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        const string Prefix = "Stratos.MediaServer.Tests.Plugins.FakePlugin";
        plugins.Should().ContainSingle().Which.UnhealthyExtensions.Should().BeEquivalentTo(
            [
                new ExtensionHealthDto(Prefix, ExtensionHealthState.Failing, 2),
                new ExtensionHealthDto($"{Prefix}+Enricher", ExtensionHealthState.Quarantined, 5, quarantinedAt, quarantinedAt.AddMinutes(5)),
                new ExtensionHealthDto($"{Prefix}+Scanner", ExtensionHealthState.Retrying, 6, quarantinedAt, quarantinedAt.AddMinutes(5)),
            ],
            options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that the real quarantine of the server is wired to the list: nothing has failed, so nothing is reported.</summary>
    [Fact]
    public async Task GetPlugins_NothingFailed_ReportsNoUnhealthyExtensions()
    {
        // Arrange
        using var host = TestHost.Create([new FakePlugin("video")]);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>(
            "/api/v1/plugins", StratosJson.Options, TestContext.Current.CancellationToken);

        // Assert
        plugins.Should().ContainSingle().Which.UnhealthyExtensions.Should().BeEmpty();
    }
}
