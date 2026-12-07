// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Podcasts.Discovery;

internal static class PodcastDiscoveryRegistration
{
    internal static void AddPodcastDiscovery(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PodcastDiscoveryOptions>().Bind(configuration.GetSection("Discovery"));
        services.TryAddSingleton<PodcastDiscoveryService>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, PodcastDirectoryOutsideService>());
        services.AddHttpClient(PodcastDiscoveryService.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("StratosMediaServer/0.1");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new PodcastDirectoryOriginHandler(GuardedHttp.CreateHandler(OutboundAddressPolicy.Public)));
    }
}

/// <summary>The admin's outside-services inventory entry; directory searches reveal search text and the server IP.</summary>
/// <param name="options">Whether the admin enabled this directory.</param>
internal sealed class PodcastDirectoryOutsideService(IOptions<PodcastDiscoveryOptions> options) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe() =>
    [
        new OutsideService("apple-podcasts", "Apple Podcasts directory (search text)", options.Value.Enabled, ["itunes.apple.com"])
        {
            PurposeKey = "podcasts.appleDirectory",
            Purpose = "Searches Apple Podcasts when you request a directory search.",
        },
    ];
}
