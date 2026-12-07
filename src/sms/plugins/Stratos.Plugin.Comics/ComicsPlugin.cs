// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Collections;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Comics.Collections;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Queries;
using Stratos.Plugin.Comics.Scanning;
using Stratos.Plugin.Comics.Stages;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Comics;

/// <summary>
/// The built-in plugin for comics and manga: series folders, issues and volumes in CBZ, CBR, CB7, and CBT archives
/// (CMX-01). The archive stage reads pages in natural order and ComicInfo.xml (reading direction, page types, credits);
/// the images stage stores the cover. The page API is CMX-02.
/// </summary>
/// <remarks>
/// Like every plugin it can be switched off (<c>Plugins:comics:Enabled=false</c>); comics are not part of v1 (D-22).
/// </remarks>
public sealed class ComicsPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_comics_</c>).</summary>
    public const string PluginId = "comics";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Comics", "0.1.0", PluginKind.DomainProvider, MediaType.Comic);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01).
        services.TryAddSingleton(TimeProvider.System);
        services.AddComicData();
        services.TryAddScoped<IComicReadingQueries, ComicReadingQueries>();
        services.AddScoped<ICollectionSource>(provider => new ComicCollectionSource(provider.GetRequiredService<IComicStore>(), CollectionSource.ComicStoryArc));
        services.AddScoped<ICollectionSource>(provider => new ComicCollectionSource(provider.GetRequiredService<IComicStore>(), CollectionSource.ComicSeriesGroup));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, ComicScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, ComicItemResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, ComicArchiveStage>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmbeddedImageReader, ComicCoverReader>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, ComicImagesStage>());
    }
}
