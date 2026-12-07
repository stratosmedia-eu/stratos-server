// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests that <see cref="IVideoMetadataEnricher"/> extensions run through the safe invoker after provider merging.</summary>
public sealed class VideoMetadataEnrichmentTests
{
    private static MetadataRequest Movie() =>
        new(new ItemIdentity(ItemKind.Movie, "x") { ExternalIds = new ExternalIdsDto([KeyValuePair.Create("tmdb", "900001")]) });

    /// <summary>Verifies that enrichers run in priority order, each seeing the result of the one before, and a throwing one is skipped.</summary>
    [Fact]
    public async Task EnrichAsync_WithEnrichers_RunsThemInOrderAndSkipsTheFailingOne()
    {
        // Arrange
        var late = new RatingEnricher { Priority = 30 };
        var failing = new FailingEnricher { Priority = 20 };
        var early = new SuffixEnricher { Priority = 10 };
        using var host = TmdbTestHost.Create(null, null, late, failing, early);
        var metadata = new ItemMetadata { Title = "The Lantern Keepers" };

        // Act
        var result = await host.Enrichment.EnrichAsync(Movie(), metadata, TestContext.Current.CancellationToken);

        // Assert
        result.Title.Should().Be("The Lantern Keepers [enriched]");
        result.CommunityRating.Should().Be(9.5);
        late.TitleSeen.Should().Be("The Lantern Keepers [enriched]", "it runs after the first one");
        failing.Calls.Should().Be(1);
    }

    /// <summary>Verifies that a provider returns its own answer without running enrichers.</summary>
    [Fact]
    public async Task GetMetadataAsync_Found_DoesNotRunEnrichers()
    {
        // Arrange
        var enricher = new SuffixEnricher();
        using var host = TmdbTestHost.Create(null, null, enricher);
        host.Handler.On("movie/900001", FakeTmdbHandler.Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        enricher.Calls.Should().Be(0);
    }

    private sealed class SuffixEnricher : IVideoMetadataEnricher
    {
        public int Priority { get; init; } = 100;

        public int Calls { get; private set; }

        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(metadata with { Title = metadata.Title + " [enriched]" });
        }
    }

    private sealed class RatingEnricher : IVideoMetadataEnricher
    {
        public int Priority { get; init; } = 100;

        public string? TitleSeen { get; private set; }

        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default)
        {
            TitleSeen = metadata.Title;
            return Task.FromResult(metadata with { CommunityRating = 9.5 });
        }
    }

    private sealed class FailingEnricher : IVideoMetadataEnricher
    {
        public int Priority { get; init; } = 100;

        public int Calls { get; private set; }

        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new InvalidOperationException("a plugin bug");
        }
    }
}
