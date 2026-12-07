// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Items.Images;
using Stratos.Core.Net;

namespace Stratos.MediaServer.Images;

/// <summary>Registers the image service (VID-04).</summary>
internal static class ImageServiceCollectionExtensions
{
    /// <summary>Adds the image processor, the ingestor, and the service that serves images.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddStratosImages(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Downloads (TMDb artwork) go through the SSRF guard: no private or loopback addresses (SEC-03.2).
        services
            .AddHttpClient(ImageOriginals.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("StratosMediaServer/0.1");
            })
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<CollectionArtworkFiles>();
        services.AddSingleton<Stratos.Core.Collections.ICollectionArtworkFiles>(provider => provider.GetRequiredService<CollectionArtworkFiles>());
        services.AddSingleton<ImageOriginals>();
        services.AddSingleton<IImageIngestor, ImageIngestor>();
        services.AddSingleton<IImageService, ImageService>();
        services.AddSingleton<IPlaceholderImages, PlaceholderImages>();
        return services;
    }
}
