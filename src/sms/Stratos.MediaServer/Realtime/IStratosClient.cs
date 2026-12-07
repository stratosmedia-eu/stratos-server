// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Realtime;

/// <summary>
/// The events the server pushes to connected clients over <c>/hubs/stratos</c> (api-conventions.md, "WebSocket /
/// SignalR Events"). Each method name is the event name on the wire.
/// </summary>
/// <remarks>
/// Single DTO arguments follow the SDK's JSON conventions (camelCase). <see cref="PlaybackSync"/> has no SDK
/// DTO yet, so it takes its three fields as positional arguments. The interface is public because SignalR
/// generates the proxy that implements it at run time and cannot see an internal type.
/// </remarks>
public interface IStratosClient
{
    /// <summary>A library scan made progress.</summary>
    /// <param name="progress">Which library, which phase, and how far.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task LibraryScanProgress(ScanProgressDto progress);

    /// <summary>A scan found a root offline. Sent to server admins only (GAPS #47).</summary>
    /// <param name="alert">Which root of which library, and why.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task LibraryRootOffline(RootOfflineDto alert);

    /// <summary>Another device of the same profile changed the playback position or pause state.</summary>
    /// <param name="itemId">The item being played.</param>
    /// <param name="positionMs">The position in milliseconds.</param>
    /// <param name="isPaused">Whether playback is paused.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task PlaybackSync(Guid itemId, long positionMs, bool isPaused);

    /// <summary>An item was added to a library.</summary>
    /// <param name="item">The new item.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task ItemAdded(MediaItemSummaryDto item);

    /// <summary>An item changed.</summary>
    /// <param name="item">The item as it is now.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task ItemUpdated(MediaItemSummaryDto item);

    /// <summary>An item was removed from a library.</summary>
    /// <param name="itemId">The identifier of the removed item.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task ItemRemoved(Guid itemId);

    /// <summary>A background job started, made progress, or ended (TRK-01). Sent to server admins only.</summary>
    /// <param name="job">The job as it now is.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    Task JobProgress(BackgroundJobDto job);
}
