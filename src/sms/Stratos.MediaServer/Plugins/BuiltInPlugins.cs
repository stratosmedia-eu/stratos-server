// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Audiobooks;
using Stratos.Plugin.Ebooks;
using Stratos.Plugin.Comics;
using Stratos.Plugin.JellyfinCompat;
using Stratos.Plugin.JellyfinCompat.Endpoints;
using Stratos.MediaServer.Endpoints;
using Stratos.Plugin.Music;
using Stratos.Plugin.Podcasts;
using Stratos.Plugin.Photos;
using Stratos.Sdk.Plugins;
using Stratos.Plugin.Video;

namespace Stratos.MediaServer.Plugins;

/// <summary>The built-in plugins of this server: the ones compiled in through a project reference.</summary>
/// <remarks>
/// The list is written out instead of found by scanning assemblies, so nothing is loaded by name at run time
/// and a plugin cannot appear without a line here (and a project reference in the host). A built-in plugin
/// can be switched off or replaced in the configuration, but not removed.
/// </remarks>
internal static class BuiltInPlugins
{
    /// <summary>Creates one instance of every built-in plugin.</summary>
    /// <returns>The plugins, in no particular order.</returns>
    public static IReadOnlyList<IStratosPlugin> Create() =>
    [
        new VideoPlugin(),
        new MusicPlugin(),
        new AudiobooksPlugin(),
        new PodcastsPlugin(),
        new EbooksPlugin(),
        new ComicsPlugin(),
        new PhotosPlugin(),
        new JellyfinCompatPlugin(),
    ];

    /// <summary>Maps the routes of the enabled built-in plugins that add an API surface of their own.</summary>
    /// <remarks>
    /// Written out like the list above: mapping routes in-process is a privilege of the built-in plugins, so
    /// the plugin contract has no hook for it. A disabled plugin gets no routes.
    /// </remarks>
    /// <param name="app">The built host.</param>
    public static void MapEndpoints(WebApplication app)
    {
        var catalog = app.Services.GetRequiredService<PluginCatalog>();
        if (IsEnabled(catalog, JellyfinCompatPlugin.PluginId))
        {
            app.MapJellyfinCompat();
        }

        // The native music API (MUS-07) is part of /api/v1, but only while the music plugin is on.
        if (IsEnabled(catalog, MusicPlugin.PluginId))
        {
            app.MapGroup(ApiEndpoints.V1Prefix).MapMusicEndpoints();
        }

        if (IsEnabled(catalog, PodcastsPlugin.PluginId))
        {
            app.MapGroup(ApiEndpoints.V1Prefix).MapPodcastDiscoveryEndpoints();
        }

        if (IsEnabled(catalog, ComicsPlugin.PluginId))
        {
            app.MapGroup(ApiEndpoints.V1Prefix).MapComicEndpoints();
        }

        if (IsEnabled(catalog, EbooksPlugin.PluginId))
        {
            app.MapGroup(ApiEndpoints.V1Prefix).MapEbookEndpoints();
        }

        // The photos API (PHOTO-01) likewise, only while the photos plugin is on (it is off by default).
        if (IsEnabled(catalog, PhotosPlugin.PluginId))
        {
            app.MapGroup(ApiEndpoints.V1Prefix).MapPhotoEndpoints();
        }
    }

    /// <summary>Gets the ports the enabled built-in plugins listen on beside the server's own.</summary>
    /// <param name="catalog">The plugins and their state.</param>
    /// <param name="configuration">The server's configuration.</param>
    /// <returns>The ports; empty when no enabled plugin has one.</returns>
    public static IReadOnlyList<int> GetOwnPorts(PluginCatalog catalog, IConfiguration configuration)
    {
        if (!IsEnabled(catalog, JellyfinCompatPlugin.PluginId))
        {
            return [];
        }

        var key = $"{PluginCatalog.SectionName}:{JellyfinCompatPlugin.PluginId}:{nameof(JellyfinCompatOptions.HttpPort)}";
        return [configuration.GetValue<int?>(key) ?? JellyfinCompatOptions.DefaultHttpPort];
    }

    private static bool IsEnabled(PluginCatalog catalog, string pluginId) =>
        catalog.Plugins.Any(plugin => plugin.Descriptor.Id == pluginId && plugin.State == PluginState.Enabled);
}
