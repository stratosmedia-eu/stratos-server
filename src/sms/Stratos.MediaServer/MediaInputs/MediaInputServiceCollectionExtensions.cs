// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.MediaEngine.Inputs;

namespace Stratos.MediaServer.MediaInputs;

/// <summary>Registers the media input resolver and its loopback listener (NSRC-04).</summary>
internal static class MediaInputServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IMediaInputResolver"/> and the loopback media listener behind it, as singletons. Needs the
    /// storage providers (<c>AddStratosStorage</c>).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosMediaInputs(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LoopbackMediaLeases>();
        services.TryAddSingleton<LoopbackMediaServer>();
        services.TryAddSingleton<IMediaInputResolver, MediaInputResolver>();
        return services;
    }
}
