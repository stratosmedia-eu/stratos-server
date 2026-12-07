// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;

namespace Stratos.Core.SmartHome;

/// <summary>A channel that passes notifications to a smart-home system (Alexa, Home Assistant, ...; SEAMS-01).</summary>
/// <remarks>A seam without an implementation yet: the smart-home card may still change its shape.</remarks>
public interface ISmartHomeChannel
{
    /// <summary>Gets the channel's stable identifier.</summary>
    string ChannelId { get; }

    /// <summary>Passes one notification on.</summary>
    /// <param name="notification">The notification.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the system accepted the notification.</returns>
    Task SendAsync(Notification notification, CancellationToken cancellationToken = default);
}
