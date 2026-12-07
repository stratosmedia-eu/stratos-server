// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// A plugin for the host tests. A domain provider registers a scanner named after it; an extension plugin
/// registers two enrichers in the wrong priority order.
/// </summary>
/// <param name="id">The plugin identifier.</param>
/// <param name="kind">The plugin kind.</param>
/// <param name="mediaType">The media type a domain provider owns.</param>
internal sealed class FakePlugin(string id, PluginKind kind = PluginKind.DomainProvider, MediaType? mediaType = MediaType.Video) : IStratosPlugin
{
    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(id, $"Fake {id}", "1.2.3", kind, kind == PluginKind.DomainProvider ? mediaType : null);

    /// <summary>Gets the configuration the host passed in, or <c>null</c> when the plugin was never asked to register.</summary>
    public IConfiguration? Received { get; private set; }

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        Received = configuration;
        if (Descriptor.Kind == PluginKind.DomainProvider)
        {
            services.AddSingleton<IMediaScanner>(new Scanner(Descriptor.Id, Descriptor.MediaType!.Value));
        }
        else
        {
            services.AddSingleton<IVideoMetadataEnricher>(new Enricher(200));
            services.AddSingleton<IVideoMetadataEnricher>(new Enricher(10));
        }
    }

    /// <summary>A scanner that skips everything and remembers which plugin registered it.</summary>
    /// <param name="Owner">The identifier of the plugin that registered the scanner.</param>
    /// <param name="MediaType">The media type the scanner handles.</param>
    internal sealed record Scanner(string Owner, MediaType MediaType) : IMediaScanner
    {
        /// <inheritdoc/>
        public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(ScanDecision.Skip);
    }

    /// <summary>An enricher that changes nothing.</summary>
    /// <param name="Priority">The position of the enricher among the others.</param>
    internal sealed record Enricher(int Priority) : IVideoMetadataEnricher
    {
        /// <inheritdoc/>
        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default) =>
            Task.FromResult(metadata);
    }
}
