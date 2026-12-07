// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Web</c> configuration section: the switch for the built-in web client at <c>/web</c> (TVW-08, D-44).</summary>
public sealed class WebOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Web";

    /// <summary>
    /// Gets or sets a value indicating whether the server serves its own web client at <c>/web</c>. On by default for
    /// now (development and simple installs); a production install runs the client in its own container and turns this
    /// off (D-44). Off: <c>/web</c> answers like any unknown path.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
