// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Abstractions.Tests.Sample;

/// <summary>
/// A complete plugin written against the contract only, the way a plugin author would: a domain provider
/// for video with a scanner, a resolver, a metadata provider, and two enrichers for its own extension point.
/// </summary>
internal sealed class SamplePlugin : IStratosPlugin
{
    /// <summary>The configuration key (inside the plugin's own section) that names the fake provider's score.</summary>
    public const string ScoreKey = "Score";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new("sample_video", "Sample Video", "1.2.0-test.1", PluginKind.DomainProvider, MediaType.Video);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var score = double.Parse(configuration[ScoreKey] ?? "5", System.Globalization.CultureInfo.InvariantCulture);
        services.AddSingleton<IMediaScanner, SampleScanner>();
        services.AddSingleton<IItemResolver, SampleResolver>();
        services.AddSingleton<IMetadataProvider>(new SampleMetadataProvider(score));
        services.AddScoped<IVideoMetadataEnricher, LateEnricher>();
        services.AddScoped<IVideoMetadataEnricher, EarlyEnricher>();
    }

    private sealed class SampleScanner : IMediaScanner
    {
        public MediaType MediaType => MediaType.Video;

        public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var decision = entry switch
            {
                { IsDirectory: true, Name: "extras" } => ScanDecision.Skip,
                { IsDirectory: true } => ScanDecision.Descend,
                _ when entry.Name.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase) => ScanDecision.Resolve,
                _ => ScanDecision.Skip,
            };
            return ValueTask.FromResult(decision);
        }
    }

    private sealed class SampleResolver : IItemResolver
    {
        public MediaType MediaType => MediaType.Video;

        public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // "Show/S01E02.mkv" is an episode; any other .mkv is a movie named after its file.
            var segments = entry.Path.Split('/');
            var name = System.IO.Path.GetFileNameWithoutExtension(entry.Name);
            if (segments.Length == 2 && name is ['S', _, _, 'E', _, _])
            {
                var series = new ItemIdentity(ItemKind.Series, segments[0]);
                var season = new ItemIdentity(ItemKind.Season, $"Season {int.Parse(name[1..3], System.Globalization.CultureInfo.InvariantCulture)}")
                {
                    IndexNumber = int.Parse(name[1..3], System.Globalization.CultureInfo.InvariantCulture),
                    Parent = series,
                };
                var episode = new ItemIdentity(ItemKind.Episode, name)
                {
                    IndexNumber = int.Parse(name[4..6], System.Globalization.CultureInfo.InvariantCulture),
                    Parent = season,
                };
                return ValueTask.FromResult<ItemResolution?>(new ItemResolution(episode));
            }

            return ValueTask.FromResult(name.Length == 0 ? null : new ItemResolution(new ItemIdentity(ItemKind.Movie, name)));
        }
    }

    private sealed class SampleMetadataProvider(double score) : IMetadataProvider
    {
        public string Name => "sample";

        public MediaType MediaType => MediaType.Video;

        public int Priority => 10;

        public bool Supports(ItemKind kind) => kind == ItemKind.Movie;

        public Task<MetadataResult> GetMetadataAsync(MetadataRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = request.Item.Title switch
            {
                "Offline" => MetadataResult.Unavailable("sample service is down"),
                "Nobody Knows" => MetadataResult.NotFound(),
                var title => MetadataResult.Found(new ItemMetadata
                {
                    Title = title,
                    CommunityRating = score,
                    ExternalIds = new ExternalIdsDto([new("sample", "42")]),
                }),
            };
            return Task.FromResult(result);
        }
    }

    private sealed class EarlyEnricher : IVideoMetadataEnricher
    {
        public int Priority => 10;

        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default) =>
            Task.FromResult(metadata with { Genres = [.. metadata.Genres, "early"] });
    }

    /// <summary>Keeps the default priority, so it runs after <see cref="EarlyEnricher"/> although it is registered first.</summary>
    private sealed class LateEnricher : IVideoMetadataEnricher
    {
        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default) =>
            Task.FromResult(metadata with { Genres = [.. metadata.Genres, "late"] });
    }
}
