// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;

namespace Stratos.Plugin.Podcasts;

/// <summary>
/// Tells the admin's "outside services" view that the Podcasts plugin fetches the feeds people add. The hosts are the
/// addresses of those feeds, so none is fixed (D-25).
/// </summary>
internal sealed class PodcastFeedsOutsideService : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe() =>
    [
        new OutsideService("podcast-feeds", "Podcast feeds", true, [])
        {
            PurposeKey = "podcasts.feeds",
            Purpose = "Downloads the podcast feeds and episodes you add.",
        },
    ];
}
