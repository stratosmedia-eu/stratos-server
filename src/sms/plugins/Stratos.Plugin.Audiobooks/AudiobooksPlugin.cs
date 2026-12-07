// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Core.Scanning;
using Stratos.Plugin.Audiobooks.Data;
using Stratos.Plugin.Audiobooks.Enrichment;
using Stratos.Plugin.Audiobooks.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Audiobooks;

/// <summary>
/// The built-in plugin for audiobooks: books, authors, narrators, book series, and each book's timeline of files and
/// chapters (ABK-01). Its scanner and resolver make one item per book, a single file or a folder of files; reading
/// chapters and tags is ABK-02. Other plugins add to it through <see cref="Abstractions.Audiobooks.IAudiobookMetadataEnricher"/>.
/// </summary>
/// <remarks>
/// Like every plugin it can be switched off (<c>Plugins:audiobooks:Enabled=false</c>); audiobooks are not part of v1
/// (D-22), so a v1 deployment may ship with it off. Off, it registers nothing and its media type has no scanner.
/// </remarks>
public sealed class AudiobooksPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_audiobooks_</c>).</summary>
    public const string PluginId = "audiobooks";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Audiobooks", "0.1.0", PluginKind.DomainProvider, MediaType.Audiobook);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01). Scanner and resolver are pure: names only.
        services.AddAudiobookData();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, AudiobookMetadataStage>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, AudiobookScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, AudiobookItemResolver>());
    }
}
