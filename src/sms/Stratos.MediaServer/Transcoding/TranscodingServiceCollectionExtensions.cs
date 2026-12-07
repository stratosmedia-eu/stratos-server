// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Transcoding;

/// <summary>Registers FFmpeg capability probing and its background job.</summary>
internal static class TranscodingServiceCollectionExtensions
{
    /// <summary>Adds the in-memory probe state, its job handler, and the startup scheduler.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosTranscodingProbe(this IServiceCollection services)
    {
        services.AddSingleton<TranscodingCapabilityProbe>();
        services.AddScoped<IBackgroundJobHandler, TranscodingProbeJobHandler>();
        services.AddHostedService<TranscodingProbeScheduler>();
        return services;
    }
}
