// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Events;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Music.Analysis;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Images;
using Stratos.Plugin.Music.Metadata.Lrclib;
using Stratos.Plugin.Music.Metadata.MusicBrainz;
using Stratos.Plugin.Music.Scanning;
using Stratos.Plugin.Music.Stages;
using Stratos.Plugin.Music.Tags;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Music;

/// <summary>
/// The built-in plugin for music: artists, albums, and tracks. Its own tables (MUS-01), the scanner and resolver, the tags
/// stage that files tracks under albums, and the covers stage (MUS-02); MusicBrainz and the Cover Art Archive (MUS-03);
/// lyrics (MUS-05).
/// </summary>
public sealed class MusicPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_music_</c>).</summary>
    public const string PluginId = "music";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Music", "0.1.0", PluginKind.DomainProvider, MediaType.Music);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01). Scanner and resolver are pure: names only.
        services.AddMusicData();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, MusicScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, MusicItemResolver>());

        // Tags (MUS-02): read through the storage providers, so SMB roots work the same as local ones.
        services.TryAddSingleton<ITagReader, TagLibTagReader>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, MusicTagsStage>());

        // MusicBrainz (MUS-03): after the tags, for albums the tags did not identify; one request per second.
        services.AddMusicBrainz(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, MusicBrainzStage>());

        // Lyrics (MUS-05): a .lrc next to the track, then its tags, then LRCLIB (off until the admin turns it on).
        services.AddLrclib(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, LyricsStage>());

        // Loudness and waveforms (MUS-04): low-priority jobs after every added or changed track.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBackgroundJobHandler, AnalyzeTrackJobHandler>());
        services.TryAddScoped<AnalyzeTrackEnqueuer>();
        services.AddSingleton<Stratos.Core.Jobs.Backfill.IAnalysisBackfillSource, LoudnessBackfillSource>();
        services.AddScoped<IEventSubscriber<ItemAdded>>(provider => provider.GetRequiredService<AnalyzeTrackEnqueuer>());
        services.AddScoped<IEventSubscriber<ItemUpdated>>(provider => provider.GetRequiredService<AnalyzeTrackEnqueuer>());

        // Covers: embedded in a track first, else a file in the album's folder, else the Cover Art Archive (MUS-03);
        // served through VID-04's image store.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmbeddedImageReader, TagLibEmbeddedImageReader>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, MusicImagesStage>());
    }
}
