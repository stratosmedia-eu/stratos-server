// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Mdns</c> configuration section: LAN discovery of the server by mDNS/DNS-SD (<c>_stratos._tcp</c>, CLI-CORE-03).</summary>
public sealed class MdnsOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Mdns";

    /// <summary>
    /// Gets or sets a value indicating whether the server announces itself on the local network. On by default. While
    /// unclaimed it announces its ID and version for the setup (D-16); once claimed only its name and port.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
