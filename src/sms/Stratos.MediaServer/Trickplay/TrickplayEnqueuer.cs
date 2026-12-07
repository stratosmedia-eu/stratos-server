// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Trickplay;

/// <summary>
/// Queues a trickplay job (low priority) for a video item that was added or changed. The job ends at once when the sprites
/// are current, so the repeat after a metadata change costs one database read; a pending job for the item is not queued twice.
/// </summary>
/// <param name="queue">The job queue.</param>
internal sealed class TrickplayEnqueuer(IBackgroundJobQueue queue) : IEventSubscriber<ItemAdded>, IEventSubscriber<ItemUpdated>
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
        TrickplayJobHandler.IsVideo(kind)
            ? queue.EnqueueAsync(new BackgroundJobRequest(TrickplayJobHandler.JobKind, itemId, BackgroundJobPriority.Low), cancellationToken)
            : Task.CompletedTask;
}
