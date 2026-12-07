// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Intro;

/// <summary>
/// Queues a fingerprint job (low priority) for an episode that was added or changed, when <c>fpcalc</c> is installed. Without
/// it nothing is queued: the feature is off, and the health check says why (INTRO-01 acceptance).
/// </summary>
/// <param name="queue">The job queue.</param>
/// <param name="fpcalc">The fingerprint tool.</param>
internal sealed class FingerprintEnqueuer(IBackgroundJobQueue queue, IFpcalc fpcalc) : IEventSubscriber<ItemAdded>, IEventSubscriber<ItemUpdated>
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
        kind == ItemKind.Episode && fpcalc.IsAvailable()
            ? queue.EnqueueAsync(new BackgroundJobRequest(FingerprintJobHandler.JobKind, itemId, BackgroundJobPriority.Low), cancellationToken)
            : Task.CompletedTask;
}
