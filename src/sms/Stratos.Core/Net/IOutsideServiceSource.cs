// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>
/// Describes the outside services one part of the server (a built-in plugin, the host) is set up to contact. Each part
/// that makes outbound calls registers one, so the list for the admin cannot miss a service (D-25: the server contacts
/// only what its admin turned on, and shows every one of them and why).
/// </summary>
public interface IOutsideServiceSource
{
    /// <summary>Lists the services with their current state, read from the configuration.</summary>
    /// <returns>The services; none when this part contacts nothing.</returns>
    IReadOnlyList<OutsideService> Describe();
}
