// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Discovery;
using Stratos.Plugin.Podcasts.Feeds;
using Stratos.Plugin.Podcasts.Refresh;
using Stratos.Plugin.Podcasts.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Podcasts;

/// <summary>
/// The built-in plugin for podcasts: shows and episodes from RSS and Atom feeds (POD-01). Feeds are read by a hardened
/// parser, fetched only through the address guard with conditional requests, and refreshed on a schedule. Subscriptions
/// per account, downloads and the API are POD-02.
/// </summary>
/// <remarks>
/// Like every plugin it can be switched off (<c>Plugins:podcasts:Enabled=false</c>); podcasts are not part of v1 (D-22).
/// Off, it registers nothing: no feed is fetched and the refresh worker does not run.
/// </remarks>
public sealed class PodcastsPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_podcasts_</c>).</summary>
    public const string PluginId = "podcasts";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Podcasts", "0.1.0", PluginKind.DomainProvider, MediaType.Podcast);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Registrations only, no work (PLGH-01).
        services.AddOptions<PodcastOptions>().Bind(configuration);
        services.TryAddSingleton(TimeProvider.System);
        services.AddPodcastData();
        services.AddPodcastDiscovery(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, PodcastScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, PodcastItemResolver>());

        // Feeds come from addresses users type: only through the address guard, public addresses only (SEC-03.2).
        services.TryAddSingleton<PodcastFeedClient>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, PodcastFeedsOutsideService>());
        services
            .AddHttpClient(PodcastFeedClient.HttpClientName, ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public));
        // Scoped: they publish domain events, and the server's event publisher is scoped.
        services.TryAddScoped<RefreshPodcastHandler>();
        services.TryAddScoped<AddPodcastHandler>();
        services.AddHostedService<PodcastRefreshWorker>();
    }

    private static void ConfigureClient(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<PodcastOptions>>().Value;
        client.Timeout = options.RequestTimeout > TimeSpan.Zero ? options.RequestTimeout : new PodcastOptions().RequestTimeout;
        client.MaxResponseContentBufferSize = Math.Clamp(options.MaxFeedBytes, 1, int.MaxValue);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("StratosMediaServer", "0.1"));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/atom+xml, application/xml;q=0.9, text/xml;q=0.9, */*;q=0.1");
    }
}
