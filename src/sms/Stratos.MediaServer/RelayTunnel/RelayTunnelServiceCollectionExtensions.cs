// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>Registers the relay connector (<c>Stratos:Relay</c>, PoC job P3). Nothing of it runs unless the relay is configured.</summary>
internal static class RelayTunnelServiceCollectionExtensions
{
    /// <summary>Adds the connector's options, and when a relay is configured, the hosted service and Kestrel's tunnel transport.</summary>
    /// <param name="services">The services.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosRelayTunnel(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RelayTunnelOptions>()
            .Bind(configuration.GetSection(RelayTunnelOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RelayTunnelOptions>, RelayTunnelOptionsValidator>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, RelayOutsideService>());

        var configured = configuration.GetSection(RelayTunnelOptions.SectionName).Get<RelayTunnelOptions>()?.IsConfigured == true;
        if (!configured)
        {
            return services;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TunnelDispatcher>();
        services.AddSingleton<ServerTunnelCertificate>();
        services.AddSingleton<TunnelAcceptor>();
        services.AddSingleton<RelayConnectorService>();
        services.AddHostedService(provider => provider.GetRequiredService<RelayConnectorService>());

        // After Kestrel's own socket factory, so Kestrel asks this one first for IP endpoints.
        services.AddSingleton<IConnectionListenerFactory, TunnelTransportFactory>();
        return services;
    }

    /// <summary>Adds the tunnel's request rules; call it right after the error handling, before the trusted proxies.</summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosRelayTunnel(this WebApplication app)
    {
        app.UseMiddleware<TunnelRequestMiddleware>();
        return app;
    }
}
