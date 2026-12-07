// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Plugin.Abstractions.Metadata;

namespace Stratos.Plugin.Video.Metadata.Local;

/// <summary>Registers the provider of local metadata (<c>.nfo</c> and artwork).</summary>
internal static class LocalMetadataServiceCollectionExtensions
{
    /// <summary>Registers <see cref="LocalMetadataProvider"/>.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>Registrations only, no work.</remarks>
    public static IServiceCollection AddLocalMetadata(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMetadataProvider, LocalMetadataProvider>());
        return services;
    }
}
