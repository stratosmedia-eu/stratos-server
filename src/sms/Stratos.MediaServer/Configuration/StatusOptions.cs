// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The switches of the status page and status endpoint (ADM-04.4, D-30).</summary>
public sealed class StatusOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Status";

    /// <summary>Gets or sets whether the home network sees the counts without signing in. On by default (D-30).</summary>
    public bool HomeNetworkCountsEnabled { get; set; } = true;

    /// <summary>Gets or sets whether a caller from outside the home network may use the status after signing in as a server admin. Off by default: they get 404.</summary>
    public bool RemoteAccessEnabled { get; set; }
}
