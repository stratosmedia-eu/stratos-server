// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.Plugin.Music.Analysis;

/// <summary>Queues an analysis job (low priority) for a track that was added or changed. The job ends at once when the numbers are current.</summary>
/// <param name="queue">The job queue.</param>
internal sealed class AnalyzeTrackEnqueuer(IBackgroundJobQueue queue) : IEventSubscriber<ItemAdded>, IEventSubscriber<ItemUpdated>
{
    /// <inheritdoc/>
    public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return EnqueueAsync(domainEvent.ItemId, domainEvent.Kind, cancellationToken);
    }

    /// <inheritdoc/>
    public Task HandleAsync(ItemUpdated domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return EnqueueAsync(domainEvent.ItemId, domainEvent.Kind, cancellationToken);
    }

    private Task EnqueueAsync(Guid itemId, ItemKind kind, CancellationToken cancellationToken) =>
        kind == ItemKind.Track
            ? queue.EnqueueAsync(new BackgroundJobRequest(AnalyzeTrackJobHandler.JobKind, itemId, BackgroundJobPriority.Low), cancellationToken)
            : Task.CompletedTask;
}
