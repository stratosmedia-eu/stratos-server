// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>One followed show as an OPML file lists it (POD-03).</summary>
/// <param name="Title">The show's title.</param>
/// <param name="FeedUrl">The feed's address (http or https).</param>
public sealed record PodcastSubscription(string Title, Uri FeedUrl);
