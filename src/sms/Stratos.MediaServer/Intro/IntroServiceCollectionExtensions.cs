// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Items.Queries;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Intro;

/// <summary>Registers the audio fingerprints of intro detection (INTRO-01).</summary>
internal static class IntroServiceCollectionExtensions
{
    /// <summary>Registers <c>fpcalc</c>, the <c>intro.fingerprint</c> job, the subscribers that queue it, and the health note.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The configuration, for <see cref="IntroOptions"/>.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosIntro(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IntroOptions>().Bind(configuration.GetSection(IntroOptions.SectionName));
        services.AddHostedService<FailedAudioPruner>();
        services.AddSingleton<IFpcalc, ProcessFpcalc>();
        services.AddSingleton<IItemSegmentSource, IntroDetectionCache>();
        services.AddSingleton<ItemSegmentsQuery>();
        services.AddScoped<IBackgroundJobHandler, FingerprintJobHandler>();
        services.AddSingleton<Stratos.Core.Jobs.Backfill.IAnalysisBackfillSource, FingerprintBackfillSource>();
        services.AddScoped<FingerprintEnqueuer>();
        services.AddScoped<IEventSubscriber<ItemAdded>>(provider => provider.GetRequiredService<FingerprintEnqueuer>());
        services.AddScoped<IEventSubscriber<ItemUpdated>>(provider => provider.GetRequiredService<FingerprintEnqueuer>());
        services.AddHealthChecks().AddCheck<FpcalcHealthCheck>("fpcalc", tags: ["ready"]);
        return services;
    }
}
