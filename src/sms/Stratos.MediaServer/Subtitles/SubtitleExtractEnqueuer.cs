// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Subtitles;

/// <summary>
/// Queues a low-priority <c>subtitles.extract</c> job for a film or an episode that was added or changed and has an embedded text
/// subtitle track (D6). Items without one are not queued; the job itself finds a cached item at once.
/// </summary>
/// <param name="queue">The job queue.</param>
/// <param name="subtitles">The subtitle service, which tells whether the item has embedded text tracks.</param>
internal sealed class SubtitleExtractEnqueuer(IBackgroundJobQueue queue, SubtitleService subtitles) : IEventSubscriber<ItemAdded>, IEventSubscriber<ItemUpdated>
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

    private async Task EnqueueAsync(Guid itemId, ItemKind kind, CancellationToken cancellationToken)
    {
        if ((kind != ItemKind.Movie && kind != ItemKind.MoviePart && kind != ItemKind.Episode) || !await subtitles.HasEmbeddedTextAsync(itemId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await queue.EnqueueAsync(new BackgroundJobRequest(SubtitleExtractJobHandler.JobKind, itemId, BackgroundJobPriority.Low), cancellationToken).ConfigureAwait(false);
    }
}
