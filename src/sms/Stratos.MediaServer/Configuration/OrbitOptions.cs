// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Orbit</c> configuration section: the switch for the store (ORB-03, after v1) and the official catalog's address.</summary>
/// <remarks>
/// There is no setting for third-party stores and none for the official keys: an admin adds third-party stores in the
/// store's settings (behind the warning), and the official keys are pinned in the server (D-05).
/// </remarks>
public sealed class OrbitOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Orbit";

    /// <summary>The official catalog's address until the owner decides where Orbit is hosted (ORB-05).</summary>
    public const string DefaultOfficialCatalogUrl = "https://orbit.stratosmedia.eu/v1/catalog.json";

    /// <summary>
    /// Gets or sets a value indicating whether the store is on. Off by default, as in every v1 deployment: then no
    /// <c>/api/v1/store</c> route exists (404) and the server never contacts a store.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the https URL of the official catalog.</summary>
    public string OfficialCatalogUrl { get; set; } = DefaultOfficialCatalogUrl;
}
