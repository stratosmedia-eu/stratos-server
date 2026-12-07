// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Events;

namespace Stratos.MediaServer.Realtime;

/// <summary>Forwards <see cref="ProgressReported"/> to the other devices of the same profile as <c>PlaybackSync</c> (PROG-01).</summary>
/// <param name="hub">The hub to push through.</param>
/// <remarks>The reporting device is in the group too; a client ignores a sync that carries its own position.</remarks>
internal sealed class PlaybackSyncBroadcaster(IHubContext<StratosHub, IStratosClient> hub) : IEventSubscriber<ProgressReported>
{
    /// <inheritdoc/>
    public Task HandleAsync(ProgressReported domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return hub.Clients.Group(HubGroups.Profile(domainEvent.ProfileId)).PlaybackSync(domainEvent.ItemId, domainEvent.PositionMs, domainEvent.IsPaused);
    }
}
