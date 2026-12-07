// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Events;
using Stratos.MediaServer.Realtime;

namespace Stratos.MediaServer.Jobs;

/// <summary>Forwards <see cref="BackgroundJobChanged"/> to server admins as <c>JobProgress</c> (TRK-01).</summary>
/// <param name="hub">The hub to push through.</param>
internal sealed class JobProgressBroadcaster(IHubContext<StratosHub, IStratosClient> hub) : IEventSubscriber<BackgroundJobChanged>
{
    /// <inheritdoc/>
    public Task HandleAsync(BackgroundJobChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return hub.Clients.Group(HubGroups.AdminEvents).JobProgress(domainEvent.Job);
    }
}
