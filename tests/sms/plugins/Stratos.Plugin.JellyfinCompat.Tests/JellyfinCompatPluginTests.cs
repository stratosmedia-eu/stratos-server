// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests the plugin's description and its settings.</summary>
public sealed class JellyfinCompatPluginTests
{
    /// <summary>Verifies the description the server lists: an extension that is not about one media type.</summary>
    [Fact]
    public void Descriptor_Always_DescribesAnExtension()
    {
        // Act
        var descriptor = new JellyfinCompatPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("jellyfin_compat");
        descriptor.Kind.Should().Be(PluginKind.Extension);
        descriptor.MediaType.Should().BeNull();
    }

    /// <summary>Verifies the defaults: Jellyfin's port and product name, discovery on Jellyfin's UDP port.</summary>
    [Fact]
    public void Options_NothingConfigured_UseJellyfinsDefaults()
    {
        // Act
        var options = BindOptions([]);

        // Assert
        options.HttpPort.Should().Be(8096);
        options.ProductName.Should().Be("Jellyfin Server");
        options.PublishedUrl.Should().BeNull();
        options.Discovery.Enabled.Should().BeTrue();
        options.Discovery.Port.Should().Be(7359);
    }

    /// <summary>Verifies that settings that cannot work stop the start-up with a message that names the section.</summary>
    /// <param name="key">The setting.</param>
    /// <param name="value">The unusable value.</param>
    [Theory]
    [InlineData("HttpPort", "0")]
    [InlineData("HttpPort", "70000")]
    [InlineData("ProductName", " ")]
    [InlineData("PublishedUrl", "media.example.test")]
    [InlineData("PublishedUrl", "ftp://media.example.test")]
    [InlineData("PublishedUrl", "https://user:password@media.example.test")]
    [InlineData("Discovery:Port", "-1")]
    public void Options_UnusableValue_IsRefused(string key, string value)
    {
        // Act
        var act = () => BindOptions(new Dictionary<string, string?> { [key] = value });

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Plugins:jellyfin_compat*");
    }

    private static JellyfinCompatOptions BindOptions(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        new JellyfinCompatPlugin().ConfigureServices(services, new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<JellyfinCompatOptions>>().Value;
    }
}
