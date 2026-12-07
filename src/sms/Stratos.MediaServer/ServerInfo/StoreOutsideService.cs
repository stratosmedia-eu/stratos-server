// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>The outside service of the host itself: the Orbit store catalog (off by default).</summary>
/// <param name="orbit">The Orbit settings.</param>
internal sealed class StoreOutsideService(OrbitOptions orbit) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe() =>
        [
            new OutsideService("orbit", "Orbit", orbit.Enabled, OutsideService.HostsOf(orbit.OfficialCatalogUrl))
            {
                PurposeKey = "catalog.orbit",
                Purpose = "Reads the Orbit catalog when you browse the store for plugins and themes.",
            },
        ];
}
