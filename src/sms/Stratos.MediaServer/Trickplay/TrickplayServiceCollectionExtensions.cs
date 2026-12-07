// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Trickplay;

/// <summary>Registers trickplay sprite generation (TRK-02).</summary>
internal static class TrickplayServiceCollectionExtensions
{
    /// <summary>Registers the <c>trickplay.generate</c> job handler and the subscribers that queue it.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosTrickplay(this IServiceCollection services)
    {
        services.AddScoped<IBackgroundJobHandler, TrickplayJobHandler>();
        services.AddSingleton<Stratos.Core.Jobs.Backfill.IAnalysisBackfillSource, TrickplayBackfillSource>();
        services.AddSingleton<Stratos.Core.Trickplay.ITrickplayReader, TrickplayReader>();
        services.AddScoped<TrickplayEnqueuer>();
        services.AddScoped<IEventSubscriber<ItemAdded>>(provider => provider.GetRequiredService<TrickplayEnqueuer>());
        services.AddScoped<IEventSubscriber<ItemUpdated>>(provider => provider.GetRequiredService<TrickplayEnqueuer>());
        return services;
    }
}
