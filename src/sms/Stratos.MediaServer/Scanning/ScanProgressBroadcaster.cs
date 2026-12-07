// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Events;
using Stratos.MediaServer.Realtime;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Scanning;

/// <summary>Forwards <see cref="LibraryScanProgressed"/> to the clients that may see the library, and to admins, as <c>LibraryScanProgress</c> (LIB-03.5, GAPS #47).</summary>
/// <param name="hub">The hub to push through.</param>
internal sealed class ScanProgressBroadcaster(IHubContext<StratosHub, IStratosClient> hub) : IEventSubscriber<LibraryScanProgressed>
{
    /// <inheritdoc/>
    public Task HandleAsync(LibraryScanProgressed domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return hub.Clients.Groups(HubGroups.ForLibraryEvent(domainEvent.LibraryId)).LibraryScanProgress(
            new ScanProgressDto(domainEvent.LibraryId, domainEvent.Phase, domainEvent.Scanned, domainEvent.Total));
    }
}
