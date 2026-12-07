// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Database.Migrations;
using Stratos.MediaServer.Plugins;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests for the in-process plugin host: which plugins register their services, and with what.</summary>
public sealed class PluginHostTests
{
    /// <summary>Verifies that a plugin is enabled when the configuration says nothing about it.</summary>
    [Fact]
    public void CreateBuilder_PluginNotConfigured_RegistersItsServices()
    {
        // Arrange
        var video = new FakePlugin("video");
        using var host = TestHost.Create([video]);

        // Act
        using var app = host.Build();

        // Assert
        app.Services.GetServices<IMediaScanner>().Should().ContainSingle().Which.Should().Be(new FakePlugin.Scanner("video", MediaType.Video));
        StateOf(app.Services, "video").Should().Be(PluginState.Enabled);
    }

    /// <summary>Verifies the acceptance rule: with the video plugin disabled, no video scanner is registered.</summary>
    [Fact]
    public void CreateBuilder_PluginDisabled_RegistersNoneOfItsServices()
    {
        // Arrange
        var video = new FakePlugin("video");
        var music = new FakePlugin("music", mediaType: MediaType.Music);
        using var host = TestHost.Create([video, music], "--Plugins:video:Enabled=false");

        // Act
        using var app = host.Build();

        // Assert
        video.Received.Should().BeNull("a disabled plugin is never asked to register");
        app.Services.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Music);
        StateOf(app.Services, "video").Should().Be(PluginState.Disabled);
        StateOf(app.Services, "music").Should().Be(PluginState.Enabled);
    }

    /// <summary>Verifies that a plugin sees its own configuration section and nothing else, such as the connection string.</summary>
    [Fact]
    public void CreateBuilder_EnabledPlugin_ReceivesOnlyItsOwnSection()
    {
        // Arrange
        var video = new FakePlugin("video");
        using var host = TestHost.Create(
            [video],
            "--Plugins:video:Language=hr",
            "--Plugins:music:Language=en",
            "--Database:ConnectionString=Data Source=secret.db");

        // Act
        using var app = host.Build();

        // Assert
        video.Received!["Language"].Should().Be("hr");
        video.Received.AsEnumerable().Select(pair => pair.Key).Should().OnlyContain(key => key.StartsWith("Plugins:video", StringComparison.OrdinalIgnoreCase));
        video.Received["Database:ConnectionString"].Should().BeNull();
    }

    /// <summary>Verifies that the configuration can replace the built-in domain provider of a media type.</summary>
    [Fact]
    public void CreateBuilder_ProviderSelected_ReplacesTheOtherDomainProvider()
    {
        // Arrange
        var video = new FakePlugin("video");
        var other = new FakePlugin("other_video");
        using var host = TestHost.Create([video, other], "--Plugins:Video:Provider=other_video");

        // Act
        using var app = host.Build();

        // Assert
        video.Received.Should().BeNull("a replaced plugin is never asked to register");
        app.Services.GetServices<IMediaScanner>().Should().ContainSingle().Which.Should().Be(new FakePlugin.Scanner("other_video", MediaType.Video));
        StateOf(app.Services, "video").Should().Be(PluginState.Replaced);
        StateOf(app.Services, "other_video").Should().Be(PluginState.Enabled);
    }

    /// <summary>Verifies that two enabled domain providers for one media type stop the start-up until one is selected.</summary>
    [Fact]
    public void CreateBuilder_TwoDomainProvidersNoneSelected_Throws()
    {
        // Act
        var act = () => TestHost.Create([new FakePlugin("video"), new FakePlugin("other_video")]);

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("*other_video, video*Plugins:Video:Provider*");
    }

    /// <summary>Verifies that disabling one of two domain providers needs no selection.</summary>
    [Fact]
    public void CreateBuilder_TwoDomainProvidersOneDisabled_UsesTheOther()
    {
        // Arrange
        using var host = TestHost.Create([new FakePlugin("video"), new FakePlugin("other_video")], "--Plugins:video:Enabled=false");

        // Act
        using var app = host.Build();

        // Assert
        StateOf(app.Services, "video").Should().Be(PluginState.Disabled);
        StateOf(app.Services, "other_video").Should().Be(PluginState.Enabled);
    }

    /// <summary>Verifies that a selection the server cannot honour stops the start-up with a message naming the key.</summary>
    /// <param name="argument">The command-line argument that makes the selection invalid.</param>
    /// <param name="expectedMessage">A pattern the message must match.</param>
    [Theory]
    [InlineData("--Plugins:Video:Provider=missing", "Plugins:Video:Provider is 'missing'*available: video*")]
    [InlineData("--Plugins:Video:Provider=music", "Plugins:Video:Provider is 'music'*not a domain provider for Video*")]
    [InlineData("--Plugins:Video:Provider=subtitles", "Plugins:Video:Provider is 'subtitles'*not a domain provider for Video*")]
    [InlineData("--Plugins:Comic:Provider=video", "Plugins:Comic:Provider is 'video'*available: none*")]
    public void CreateBuilder_ProviderSelectionInvalid_Throws(string argument, string expectedMessage)
    {
        // Arrange
        FakePlugin[] plugins =
        [
            new("video"),
            new("music", mediaType: MediaType.Music),
            new("subtitles", PluginKind.Extension),
        ];

        // Act
        var act = () => TestHost.Create(plugins, argument);

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage(expectedMessage);
    }

    /// <summary>Verifies that selecting a disabled plugin as domain provider is an error, not a silent re-enable.</summary>
    [Fact]
    public void CreateBuilder_SelectedProviderDisabled_Throws()
    {
        // Act
        var act = () => TestHost.Create([new FakePlugin("video")], "--Plugins:Video:Provider=video", "--Plugins:video:Enabled=false");

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("*'video', which is disabled*");
    }

    /// <summary>Verifies that two plugins cannot share an identifier.</summary>
    [Fact]
    public void CreateBuilder_DuplicateIdentifier_Throws()
    {
        // Act
        var act = () => TestHost.Create([new FakePlugin("video"), new FakePlugin("video", PluginKind.Extension)]);

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("*identifier 'video'*");
    }

    /// <summary>Verifies that a value that is neither true nor false is refused instead of read as enabled.</summary>
    [Fact]
    public void CreateBuilder_EnabledNotABoolean_Throws()
    {
        // Act
        var act = () => TestHost.Create([new FakePlugin("video")], "--Plugins:video:Enabled=off");

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("Plugins:video:Enabled must be true or false*'off'*");
    }

    /// <summary>Verifies that a wrong plugin configuration ends the start-up with one line and exit code 1.</summary>
    [Fact]
    public async Task RunAsync_UnknownProviderSelected_ReturnsOneWithAOneLineMessage()
    {
        // Arrange
        using var host = TestHost.Create();
        using var error = new StringWriter();
        string[] args = ["--environment=Testing", $"--Stratos:DataDir={host.DataDir}", "--Plugins:Video:Provider=missing"];

        // Act
        var exitCode = await StratosHost.RunAsync(args, error);

        // Assert
        exitCode.Should().Be(1);
        error.ToString().Should().StartWith("Stratos could not start:").And.Contain("Plugins:Video:Provider");
        error.ToString().TrimEnd().Split('\n').Should().HaveCount(1);
    }

    /// <summary>Verifies that extensions registered by a plugin come out of the provider in priority order.</summary>
    [Fact]
    public void ExtensionProvider_ExtensionsFromAPlugin_AreOrderedByPriority()
    {
        // Arrange
        using var host = TestHost.Create([new FakePlugin("subtitles", PluginKind.Extension)]);
        using var app = host.Build();
        using var scope = app.Services.CreateScope();

        // Act
        var enrichers = scope.ServiceProvider.GetRequiredService<IExtensionProvider<IVideoMetadataEnricher>>().Extensions;

        // Assert
        enrichers.Select(enricher => enricher.Priority).Should().Equal(10, 200);
    }

    /// <summary>Verifies that an enabled plugin's migrations run after the core ones, into the plugin's own journal.</summary>
    [Fact]
    public async Task Migrate_EnabledPluginWithScripts_AppliesThem()
    {
        // Arrange
        using var host = TestHost.Create([new FakePlugin("video")]);
        await using var app = host.Build();

        // Act
        var applied = await app.Services.MigrateStratosDatabaseAsync(TestContext.Current.CancellationToken);

        // Assert
        app.Services.GetServices<MigrationSource>().Should().ContainSingle()
            .Which.JournalTable.Should().Be("plugin_video_schema_versions");
        applied.Should().EndWith("Stratos.MediaServer.Tests.migrations.sqlite.0001_create_plugin_video_notes.sql");
    }

    /// <summary>Verifies that a disabled plugin's migrations are not registered.</summary>
    [Fact]
    public void CreateBuilder_DisabledPluginWithScripts_RegistersNoMigrations()
    {
        // Arrange
        using var host = TestHost.Create([new FakePlugin("video")], "--Plugins:video:Enabled=false");

        // Act
        using var app = host.Build();

        // Assert
        app.Services.GetServices<MigrationSource>().Should().BeEmpty();
    }

    /// <summary>Verifies that the server itself ships a valid set of built-in plugins.</summary>
    [Fact]
    public void BuiltInPlugins_Always_FormAValidCatalog()
    {
        // Arrange
        using var host = TestHost.Create();

        // Act
        using var app = host.Build();

        // Assert
        app.Services.GetRequiredService<PluginCatalog>().Plugins.Select(plugin => plugin.Descriptor.Id).Should().OnlyHaveUniqueItems();
    }

    private static PluginState StateOf(IServiceProvider services, string pluginId) =>
        services.GetRequiredService<PluginCatalog>().Plugins.Single(plugin => plugin.Descriptor.Id == pluginId).State;
}
