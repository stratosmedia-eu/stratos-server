// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Refresh;

/// <summary>When a feed is due again: after a success at the refresh interval (longer when its <c>ttl</c> asks), after
/// failures at a wait that doubles each time, up to the longest wait.</summary>
internal static class RefreshSchedule
{
    /// <summary>Gets when a feed is due after a successful refresh.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="timeToLive">The feed's <c>ttl</c>, or <c>null</c>.</param>
    /// <param name="options">The plugin's settings.</param>
    /// <returns>The time.</returns>
    public static DateTimeOffset AfterSuccess(DateTimeOffset now, TimeSpan? timeToLive, PodcastOptions options)
    {
        var interval = Interval(options);
        var longest = Longest(options, interval);
        var wait = timeToLive is { } ttl && ttl > interval ? ttl : interval;
        return now + (wait > longest ? longest : wait);
    }

    /// <summary>Gets when a feed is due after a failed refresh.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="failureCount">The failures in a row, this one included (1 or more).</param>
    /// <param name="options">The plugin's settings.</param>
    /// <returns>The time.</returns>
    public static DateTimeOffset AfterFailure(DateTimeOffset now, int failureCount, PodcastOptions options)
    {
        var interval = Interval(options);
        var longest = Longest(options, interval);
        var factor = Math.Pow(2, Math.Clamp(failureCount - 1, 0, 30));
        var wait = interval.TotalMinutes * factor >= longest.TotalMinutes ? longest : interval * factor;
        return now + wait;
    }

    // Settings out of range fall back to the defaults: a zero interval would refresh without pause.
    private static TimeSpan Interval(PodcastOptions options) =>
        options.RefreshInterval >= TimeSpan.FromMinutes(1) ? options.RefreshInterval : new PodcastOptions().RefreshInterval;

    private static TimeSpan Longest(PodcastOptions options, TimeSpan interval) =>
        options.MaxRetryInterval >= interval ? options.MaxRetryInterval : interval;
}
