// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.SignalR;
using Stratos.Core.Events;
using Stratos.MediaServer.Realtime;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// Writes <see cref="LibraryRootOffline"/> to the log as a warning and sends it live to the admin group as
/// <c>LibraryRootOffline</c> (LIB-03.5, GAPS #47).
/// </summary>
/// <remarks>
/// Only admins: the location of a root is not for every client. The log line stays for servers nobody watches.
/// </remarks>
/// <param name="logger">The logger to write to.</param>
/// <param name="hub">The hub to push through.</param>
internal sealed partial class RootOfflineLogger(ILogger<RootOfflineLogger> logger, IHubContext<StratosHub, IStratosClient> hub) : IEventSubscriber<LibraryRootOffline>
{
    /// <inheritdoc/>
    public Task HandleAsync(LibraryRootOffline domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        LogRootOffline(logger, domainEvent.RootId, domainEvent.LibraryId, domainEvent.Location, domainEvent.HeldBack, domainEvent.MissingCount, domainEvent.KnownCount);
        return hub.Clients.Group(HubGroups.AdminEvents).LibraryRootOffline(new RootOfflineDto(
            domainEvent.LibraryId, domainEvent.RootId, domainEvent.Location, domainEvent.HeldBack, domainEvent.MissingCount, domainEvent.KnownCount, domainEvent.OccurredAt));
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Root {RootId} of library {LibraryId} at {Location} is offline for the scan (held back by the mass-missing guard: {HeldBack}, {MissingCount} of {KnownCount} items not found). Nothing in it was changed.")]
    private static partial void LogRootOffline(ILogger logger, Guid rootId, Guid libraryId, string location, bool heldBack, int missingCount, int knownCount);
}
