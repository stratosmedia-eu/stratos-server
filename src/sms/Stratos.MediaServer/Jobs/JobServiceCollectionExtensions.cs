// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Audit;
using Stratos.Core.Events;
using Stratos.MediaServer.Audit;
using Stratos.Core.Jobs;
using Stratos.Core.Jobs.Backfill;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Jobs;

/// <summary>Registers the background job queue (TRK-01).</summary>
internal static class JobServiceCollectionExtensions
{
    /// <summary>Adds the queue plugins enqueue into, the runner, and the live progress for admins.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The configuration; the <c>Jobs</c> section holds <see cref="BackgroundJobOptions"/>.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosJobs(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(configuration.GetSection(BackgroundJobOptions.SectionName).Get<BackgroundJobOptions>() ?? new BackgroundJobOptions());
        services.TryAddSingleton<BackgroundJobSignal>();
        services.TryAddSingleton<JobScheduleService>();
        services.TryAddSingleton<BackgroundJobProgress>();
        services.TryAddSingleton<BackgroundJobKinds>();
        services.TryAddSingleton<IBackgroundJobQueue, BackgroundJobQueue>();
        services.TryAddSingleton<ITranscodeActivity, HlsTranscodeActivity>();
        services.TryAddSingleton<BackgroundJobRunner>();
        services.AddHostedService(provider => provider.GetRequiredService<BackgroundJobRunner>());
        services.TryAddSingleton(configuration.GetSection(AnalysisBackfillOptions.SectionName).Get<AnalysisBackfillOptions>() ?? new AnalysisBackfillOptions());
        services.TryAddSingleton<AnalysisBackfill>();
        services.AddHostedService<AnalysisBackfillService>();
        services.TryAddSingleton<IAuditFailureLog, LoggerAuditFailureLog>();
        services.AddScoped<IBackgroundJobHandler, AuditRetentionJobHandler>();
        services.AddScoped<IBackgroundJobHandler, RatingsBackfillJobHandler>();
        services.AddHostedService<AuditRetentionScheduler>();
        services.AddHostedService<Status.PlayActivityPruner>();
        services.AddHostedService<RatingsBackfillScheduler>();
        services.TryAddSingleton<IAuditSigner, AuditCheckpointSigner>();
        services.AddHostedService<AuditCheckpointService>();
        services.AddScoped<IEventSubscriber<BackgroundJobChanged>, JobProgressBroadcaster>();
        return services;
    }
}
