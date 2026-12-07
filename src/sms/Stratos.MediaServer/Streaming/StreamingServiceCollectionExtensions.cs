// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Streaming;
using Stratos.Core.Subtitles;
using Stratos.Core.Subtitles.Commands;
using Stratos.MediaServer.Subtitles;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Streaming;

/// <summary>Registers direct play (STR-01) and the HLS sessions (STR-03): stream tokens, the opener of item files, the sessions and their reaper.</summary>
internal static class StreamingServiceCollectionExtensions
{
    /// <summary>Adds <see cref="IStreamTokens"/>, <see cref="ISubtitleService"/> (SUB-02), <see cref="IDirectPlayFiles"/>, and <see cref="HlsSessionManager"/> as the <see cref="IPlaybackSessions"/>.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosStreaming(this IServiceCollection services)
    {
        services.TryAddSingleton<IStreamTokens, StreamTokenService>();
        services.TryAddSingleton<IDirectPlayFiles, DirectPlayFiles>();
        services.TryAddSingleton<SubtitleService>();
        services.TryAddSingleton<ISubtitleService>(provider => provider.GetRequiredService<SubtitleService>());

        // BAB-02.2: where a downloaded subtitle goes (the providers of BAB-01 call the handler).
        services.TryAddSingleton<IDownloadedSubtitleFiles, DownloadedSubtitleFiles>();
        services.TryAddScoped<StoreDownloadedSubtitleHandler>();

        services.AddOptions<HlsOptions>().BindConfiguration(HlsOptions.SectionName)
            .Validate(options => options.SegmentSeconds is >= 2 and <= 30, $"{HlsOptions.SectionName}:SegmentSeconds must be 2 to 30.")
            .Validate(options => options.IdleTimeoutSeconds >= 1, $"{HlsOptions.SectionName}:IdleTimeoutSeconds must be at least 1.")
            .Validate(options => options.SegmentWaitSeconds is >= 1 and <= 300, $"{HlsOptions.SectionName}:SegmentWaitSeconds must be 1 to 300.")
            .Validate(options => options.MaxSegmentsAhead >= 1, $"{HlsOptions.SectionName}:MaxSegmentsAhead must be at least 1.")
            .Validate(options => options.MaxSessions >= 1, $"{HlsOptions.SectionName}:MaxSessions must be at least 1.")
            .ValidateOnStart();
        services.TryAddSingleton<HlsSessionManager>();
        services.Replace(ServiceDescriptor.Singleton<IPlaybackSessions>(provider => provider.GetRequiredService<HlsSessionManager>()));
        services.TryAddSingleton<IPlaybackSessionFiles>(provider => provider.GetRequiredService<HlsSessionManager>());
        services.AddHostedService<HlsSessionReaper>();

        // ENG-04: a playback asks for a missing video bitrate; the job measures it.
        services.TryAddScoped<VideoBitrateRequest>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBackgroundJobHandler, VideoBitrateJobHandler>());
        return services;
    }
}
