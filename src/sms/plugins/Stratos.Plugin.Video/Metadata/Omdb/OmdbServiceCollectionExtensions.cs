// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>Registers the OMDb ratings: the client, its key settings, the outside-service entry, and its HTTP client.</summary>
internal static class OmdbServiceCollectionExtensions
{
    /// <summary>Registers the OMDb client and its parts. The ratings fill service is not registered here: its call site is still open (VID-08.3b).</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The Video plugin's own configuration section; the settings are its <c>Omdb</c> child.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>Registrations only: a server without a stored key never contacts OMDb. Connections go through the address guard, as TMDb's do.</remarks>
    public static IServiceCollection AddOmdbRatings(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(OmdbClient)))
        {
            return services;
        }

        services.AddOptions<OmdbOptions>().Bind(configuration.GetSection(OmdbOptions.SectionName));
        services.TryAddSingleton<OmdbClient>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProviderKeySettings, OmdbKeySettings>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, OmdbOutsideService>());
        services
            .AddHttpClient(OmdbClient.HttpClientName, (provider, client) =>
            {
                client.Timeout = provider.GetRequiredService<IOptions<OmdbOptions>>().Value.RequestTimeout;
            })
            // The request address carries the admin's key (OMDb takes it only in the query): no logging handler may record it.
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public));
        return services;
    }
}
