// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Apps</c> configuration section: the switch for the Apps section (APPS-01, after v1).</summary>
public sealed class AppsOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Apps";

    /// <summary>
    /// Gets or sets a value indicating whether the Apps section is on. Off by default, as in every v1 deployment: then
    /// <c>/api/v1/apps</c> is not mapped at all and answers 404.
    /// </summary>
    public bool Enabled { get; set; }
}
