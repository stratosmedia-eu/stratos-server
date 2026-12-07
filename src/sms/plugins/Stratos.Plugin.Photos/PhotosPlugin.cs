// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Photos.Data;
using Stratos.Plugin.Photos.Scanning;
using Stratos.Plugin.Photos.Stages;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Photos;

/// <summary>
/// The built-in plugin for photos, the seventh media type (PHOTO-01, after v1): pictures and camera videos, albums by
/// folder, date taken, camera, and place from EXIF (JPEG and HEIC), thumbnails through the image store, and a timeline
/// and album API. Photos never leave the server: no metadata provider is asked about them.
/// </summary>
/// <remarks>
/// <b>Off by default</b> (<see cref="PluginDescriptor.EnabledByDefault"/>): a server turns it on with
/// <c>Plugins:photos:Enabled=true</c>. Off, it registers nothing, photo libraries cannot be created, and its API is not mapped.
/// </remarks>
public sealed class PhotosPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the prefix of its configuration section and of its tables (<c>plugin_photos_</c>).</summary>
    public const string PluginId = "photos";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Photos", "0.1.0", PluginKind.DomainProvider, MediaType.Photo) { EnabledByDefault = false };

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Registrations only, no work (PLGH-01).
        services.AddPhotoData();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IMediaScanner, PhotoScanner>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IItemResolver, PhotoItemResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, PhotoMetadataStage>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmbeddedImageReader, PhotoThumbnailReader>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, PhotoImagesStage>());
    }
}
