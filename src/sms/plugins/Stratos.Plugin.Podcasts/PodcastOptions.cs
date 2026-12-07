// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts;

/// <summary>The podcasts plugin's settings (<c>Plugins:podcasts</c>): limits on feeds and how often they are refreshed.</summary>
public sealed class PodcastOptions
{
    /// <summary>The largest feed accepted by default, in bytes (16 MiB: feeds with thousands of episodes exist).</summary>
    public const long DefaultMaxFeedBytes = 16 * 1024 * 1024;

    /// <summary>Gets or sets the largest feed accepted, in bytes.</summary>
    public long MaxFeedBytes { get; set; } = DefaultMaxFeedBytes;

    /// <summary>Gets or sets the most episodes kept from one feed (the newest).</summary>
    public int MaxEpisodes { get; set; } = 5000;

    /// <summary>Gets or sets whether the server refreshes feeds on its own. Off, feeds change only when refreshed by hand.</summary>
    public bool RefreshEnabled { get; set; } = true;

    /// <summary>Gets or sets how long after a refresh a feed is due again, unless its <c>ttl</c> asks for longer.</summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Gets or sets the longest wait after failed refreshes; the wait doubles from <see cref="RefreshInterval"/> up to this.</summary>
    public TimeSpan MaxRetryInterval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Gets or sets how often the refresh worker looks for due feeds.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets or sets how long one feed request may take.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
