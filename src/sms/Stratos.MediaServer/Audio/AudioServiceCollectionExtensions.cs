// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Audio;

namespace Stratos.MediaServer.Audio;

/// <summary>Registers audio analysis through FFmpeg (MUS-04).</summary>
internal static class AudioServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IAudioAnalyzer"/>.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosAudioAnalysis(this IServiceCollection services)
    {
        services.TryAddScoped<IAudioAnalyzer, FfmpegAudioAnalyzer>();
        return services;
    }
}
