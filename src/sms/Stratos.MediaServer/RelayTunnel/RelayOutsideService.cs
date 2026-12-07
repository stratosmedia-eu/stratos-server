// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>Lists the relay among the outside services the server contacts (D-25), on when the connector is configured.</summary>
/// <param name="options">The connector's settings.</param>
internal sealed class RelayOutsideService(IOptions<RelayTunnelOptions> options) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe()
    {
        var settings = options.Value;
        return
        [
            new OutsideService("relay", "Stratos relay", settings.IsConfigured, OutsideService.HostsOf(settings.Url))
            {
                PurposeKey = "relay.connector",
                Purpose = settings.AllowMediaRelay
                    ? "Lets your devices reach this server from outside your home through the relay; media passes through it, encrypted end to end."
                    : "Lets your devices find this server from outside your home through the relay.",
            },
        ];
    }
}
