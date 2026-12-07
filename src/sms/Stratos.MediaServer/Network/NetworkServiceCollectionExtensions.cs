// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Network;

/// <summary>Registers and applies trusted proxies and the server's addresses (NET1-01).</summary>
internal static class NetworkServiceCollectionExtensions
{
    /// <summary>Registers the network options and <see cref="LocalUrls"/>.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosNetwork(this IServiceCollection services)
    {
        services.AddOptions<NetworkOptions>().BindConfiguration(NetworkOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<NetworkOptions>, NetworkOptionsValidator>();
        services.AddSingleton<LocalUrls>();
        return services;
    }

    /// <summary>
    /// Adds <see cref="TrustedProxyMiddleware"/>. Call it before anything that reads the client's address, scheme or
    /// host: the rate limiter, authentication, and the endpoints.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    /// <exception cref="OptionsValidationException">Thrown when a network setting is invalid; read here, so the build of the host fails.</exception>
    public static WebApplication UseStratosTrustedProxies(this WebApplication app)
    {
        _ = app.Services.GetRequiredService<IOptions<NetworkOptions>>().Value;
        app.UseMiddleware<TrustedProxyMiddleware>();
        return app;
    }
}
