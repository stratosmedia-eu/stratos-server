// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Queries;
using Stratos.Plugin.Ebooks.Scanning;
using Stratos.Plugin.Ebooks.Stages;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Ebooks;

/// <summary>
/// The built-in plugin for ebooks: EPUB and PDF books, their authors and book series (EBK-01). The scanner makes one item
/// per file; the metadata stage reads the EPUB package or the PDF's XMP through the storage providers (so SMB works);
/// the images stage stores an EPUB's cover. Metadata providers (Open Library, Google Books) are EBK-01.2, not here yet.
/// </summary>
/// <remarks>
/// Like every plugin it can be switched off (<c>Plugins:ebooks:Enabled=false</c>); ebooks are not part of v1 (D-22).
/// </remarks>
public sealed class EbooksPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_ebooks_</c>).</summary>
    public const string PluginId = "ebooks";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Ebooks", "0.1.0", PluginKind.DomainProvider, MediaType.Ebook);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01).
        services.TryAddSingleton(TimeProvider.System);
        services.AddEbookData();
        services.TryAddSingleton<IEbookReadingQueries, EbookReadingQueries>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, EbookScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, EbookItemResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, EbookMetadataStage>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmbeddedImageReader, EpubCoverReader>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, EbookImagesStage>());
    }
}
