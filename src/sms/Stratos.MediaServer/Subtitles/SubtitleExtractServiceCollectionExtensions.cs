// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Jobs.Backfill;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Subtitles;

/// <summary>Registers the background subtitle extraction (D6).</summary>
internal static class SubtitleExtractServiceCollectionExtensions
{
    /// <summary>Registers the <c>subtitles.extract</c> job, the subscribers that queue it, and the backfill source.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosSubtitleExtraction(this IServiceCollection services)
    {
        services.AddScoped<IBackgroundJobHandler, SubtitleExtractJobHandler>();
        services.AddSingleton<IAnalysisBackfillSource, SubtitleExtractBackfillSource>();
        services.AddScoped<SubtitleExtractEnqueuer>();
        services.AddScoped<IEventSubscriber<ItemAdded>>(provider => provider.GetRequiredService<SubtitleExtractEnqueuer>());
        services.AddScoped<IEventSubscriber<ItemUpdated>>(provider => provider.GetRequiredService<SubtitleExtractEnqueuer>());
        return services;
    }
}
