// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;

namespace Stratos.Plugin.Abstractions.Tests.Sample;

/// <summary>
/// Drives <see cref="SamplePlugin"/> the way a host does, with a real container: the contract is enough to
/// write a plugin and to run its whole path from a scan entry to enriched metadata.
/// </summary>
public sealed class SamplePluginTests
{
    /// <summary>Verifies that the host hands the plugin only its own configuration section.</summary>
    [Fact]
    public async Task ConfigureServices_OwnSection_ReadsItsSettings()
    {
        // Arrange
        await using var services = BuildHost(score: "7.5");
        var provider = services.GetRequiredService<IExtensionProvider<IMetadataProvider>>().Extensions.Single();

        // Act
        var result = await provider.GetMetadataAsync(Request("Dune"), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        result.Metadata!.CommunityRating.Should().Be(7.5);
    }

    /// <summary>Verifies the scanner's three decisions on a small library tree.</summary>
    /// <param name="path">The entry's path relative to the root.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    /// <param name="expected">The decision the sample scanner makes.</param>
    [Theory]
    [InlineData("Dune (2021)", true, ScanDecision.Descend)]
    [InlineData("Dune (2021)/extras", true, ScanDecision.Skip)]
    [InlineData("Dune (2021)/Dune (2021).mkv", false, ScanDecision.Resolve)]
    [InlineData("Dune (2021)/poster.jpg", false, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_ReturnsTheDecision(string path, bool isDirectory, ScanDecision expected)
    {
        // Arrange
        await using var services = BuildHost();
        var scanner = services.GetRequiredService<IMediaScanner>();

        // Act
        var decision = await scanner.InspectAsync(new ScanEntry(path, isDirectory), TestContext.Current.CancellationToken);

        // Assert
        scanner.MediaType.Should().Be(MediaType.Video);
        decision.Should().Be(expected);
    }

    /// <summary>Verifies that an episode resolves with its season and series as parents.</summary>
    [Fact]
    public async Task ResolveAsync_EpisodeFile_ReturnsTheParentChain()
    {
        // Arrange
        await using var services = BuildHost();
        var resolver = services.GetRequiredService<IItemResolver>();

        // Act
        var resolution = await resolver.ResolveAsync(new ScanEntry("Severance/S01E02.mkv", isDirectory: false, 1_500_000_000), TestContext.Current.CancellationToken);

        // Assert
        var episode = resolution!.Item;
        episode.Kind.Should().Be(ItemKind.Episode);
        episode.IndexNumber.Should().Be(2);
        episode.Parent!.Kind.Should().Be(ItemKind.Season);
        episode.Parent.IndexNumber.Should().Be(1);
        episode.Parent.Parent.Should().Be(new ItemIdentity(ItemKind.Series, "Severance"));
    }

    /// <summary>Verifies the whole path: resolve, look up, then enrich in priority order rather than registration order.</summary>
    [Fact]
    public async Task Pipeline_MovieFile_EndsWithMetadataEnrichedInPriorityOrder()
    {
        // Arrange
        await using var services = BuildHost();
        await using var scope = services.CreateAsyncScope();
        var ct = TestContext.Current.CancellationToken;
        var resolution = await scope.ServiceProvider.GetRequiredService<IItemResolver>().ResolveAsync(new ScanEntry("Dune.mkv", isDirectory: false), ct);
        var request = new MetadataRequest(resolution!.Item) { Language = "hr", Path = "Dune.mkv" };

        // Act
        var metadata = ItemMetadata.Empty;
        foreach (var provider in scope.ServiceProvider.GetRequiredService<IExtensionProvider<IMetadataProvider>>().Extensions.Where(p => p.Supports(request.Item.Kind)))
        {
            if (await provider.GetMetadataAsync(request, ct) is { IsFound: true } found)
            {
                metadata = found.Metadata;
            }
        }

        foreach (var enricher in scope.ServiceProvider.GetRequiredService<IExtensionProvider<IVideoMetadataEnricher>>().Extensions)
        {
            metadata = await enricher.EnrichAsync(request, metadata, ct);
        }

        // Assert
        metadata.Title.Should().Be("Dune");
        metadata.ExternalIds.Get("sample").Should().Be("42");
        metadata.Genres.Should().Equal("early", "late");
    }

    /// <summary>Verifies that "not found" and "unavailable" come back as values, not exceptions.</summary>
    /// <param name="title">The title the sample provider reacts to.</param>
    /// <param name="expected">The status of the result.</param>
    [Theory]
    [InlineData("Nobody Knows", MetadataStatus.NotFound)]
    [InlineData("Offline", MetadataStatus.Unavailable)]
    public async Task GetMetadataAsync_ExpectedFailure_ReturnsAStatus(string title, MetadataStatus expected)
    {
        // Arrange
        await using var services = BuildHost();
        var provider = services.GetRequiredService<IMetadataProvider>();

        // Act
        var result = await provider.GetMetadataAsync(Request(title), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(expected);
        result.IsFound.Should().BeFalse();
        result.Metadata.Should().BeNull();
    }

    private static MetadataRequest Request(string title) => new(new ItemIdentity(ItemKind.Movie, title));

    /// <summary>What PLGH-02 does for an enabled plugin, reduced to its essentials.</summary>
    private static ServiceProvider BuildHost(string? score = null)
    {
        var plugin = new SamplePlugin();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = "not for plugins",
                [$"Plugins:{plugin.Descriptor.Id}:{SamplePlugin.ScoreKey}"] = score,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped(typeof(IExtensionProvider<>), typeof(ExtensionProvider<>));
        plugin.ConfigureServices(services, configuration.GetSection($"Plugins:{plugin.Descriptor.Id}"));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false, ValidateOnBuild = true });
    }
}
