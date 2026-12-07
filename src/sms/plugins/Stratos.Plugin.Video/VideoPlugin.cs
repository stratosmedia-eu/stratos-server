// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Collections;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Collections;
using Stratos.Plugin.Video.Images;
using Stratos.Plugin.Video.Metadata.Local;
using Stratos.Plugin.Video.Metadata.Omdb;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Plugin.Video.People;
using Stratos.Plugin.Video.Scanning;
using Stratos.Plugin.Video.Subtitles;
using Stratos.Plugin.Video.Texts;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Video;

/// <summary>
/// The built-in plugin for movies, TV, and anime. Today a shell: it registers a scanner and a resolver that
/// claim nothing, so the server lists the plugin and the host wiring is proven before VID-01 adds the naming
/// parser.
/// </summary>
public sealed class VideoPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables.</summary>
    public const string PluginId = "video";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Video", "0.1.0", PluginKind.DomainProvider, MediaType.Video);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01). Scanner and resolver are pure: names only.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, VideoScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, VideoItemResolver>());

        // TMDb (VID-02): registered always, but without the user's key it makes no request.
        services.AddTmdbMetadata(configuration);
        services.AddOmdbRatings(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Stratos.Core.People.IPersonRecordSource, Stratos.Plugin.Video.People.TmdbPersonSource>());

        // Local metadata (VID-03): the .nfo and artwork next to an item, read through the storage providers.
        services.AddLocalMetadata();

        // Images (VID-04): the scan phase that reads artwork, computes BlurHashes, and stores the records.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, VideoImagesStage>());

        // Collections (COLL-02): the TMDb collection of a film is kept in the metadata phase and turned into a collection after the scan.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, TmdbCollectionStage>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICollectionSource, TmdbCollectionSource>());

        // People (VID-07): the cast and crew from TMDb's credits, in the metadata phase.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, VideoPeopleStage>());

        // Texts (VID-07, GAPS #91): overview, rating and genres, in the metadata phase.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, VideoTextsStage>());

        // Subtitles (SUB-01): the subtitle files next to an item's video, found in the probing phase.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, SubtitleDiscoveryStage>());
    }
}
