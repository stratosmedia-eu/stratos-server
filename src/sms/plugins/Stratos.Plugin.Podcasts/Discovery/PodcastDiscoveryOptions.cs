// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Discovery;

/// <summary>Directory discovery settings under Plugins:podcasts:Discovery; no outside request while disabled.</summary>
public sealed class PodcastDiscoveryOptions
{
    /// <summary>Gets whether the admin permits search text and the server's public IP to be sent to Apple Podcasts.</summary>
    public bool Enabled { get; init; }
}
