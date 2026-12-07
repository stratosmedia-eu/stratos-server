// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Scanning;
using Stratos.MediaEngine.Probing;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Registers the services of the media engine.</summary>
public static class MediaEngineServiceCollectionExtensions
{
    /// <summary>
    /// Registers FFmpeg discovery (<see cref="IFfmpegProvider"/>) the runner every FFmpeg and ffprobe call goes
    /// through (<see cref="IFfmpegRunner"/>), the prober (<see cref="IMediaProber"/>), the bitrate meter
    /// (<see cref="IVideoBitrateMeter"/>), all singletons, and the scan's probing phase.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="options">Where to look for FFmpeg; <c>null</c> means the defaults (environment variable, bundled directory, <c>PATH</c>).</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// Nothing runs at registration; the first <see cref="IFfmpegProvider.GetAsync"/> does the discovery. The runner's
    /// limits are <see cref="FfmpegRunnerOptions"/> with their defaults; the host binds them to the <c>Ffmpeg</c> section.
    /// The runner logs through <c>ILogger&lt;T&gt;</c>, which the host provides.
    /// </remarks>
    public static IServiceCollection AddStratosMediaEngine(this IServiceCollection services, FfmpegOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IToolRunner, ProcessToolRunner>();
        services.TryAddSingleton(provider => new FfmpegLocator(
            options ?? new FfmpegOptions(),
            provider.GetRequiredService<IToolRunner>(),
            Environment.GetEnvironmentVariable,
            File.Exists,
            AppContext.BaseDirectory));
        services.TryAddSingleton<IFfmpegProvider, FfmpegProvider>();
        services.AddOptions<FfmpegRunnerOptions>();
        services.AddOptions<MediaEngineOptions>();
        services.TryAddSingleton(provider => new SmeSelector(
            provider.GetRequiredService<IOptions<MediaEngineOptions>>(),
            provider.GetRequiredService<IToolRunner>(),
            provider.GetRequiredService<ILogger<SmeSelector>>(),
            Environment.GetEnvironmentVariable,
            File.Exists,
            AppContext.BaseDirectory));
        services.TryAddSingleton<FfmpegLimiter>();
        services.TryAddSingleton<IFfmpegRunner, FfmpegRunner>();
        services.TryAddSingleton<IMediaProber, MediaProber>();
        services.TryAddSingleton<IVideoBitrateMeter, VideoBitrateMeter>();

        // The probing phase of the library scan (ENG-03).
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanStage, ProbeScanStage>());
        return services;
    }
}
