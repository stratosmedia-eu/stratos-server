// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>Why a feed could not be added or refreshed.</summary>
public static class PodcastErrors
{
    /// <summary>The address is not an absolute http(s) address, carries a user name or password, or is too long.</summary>
    public static Error FeedUrlInvalid { get; } = Error.Validation(
        "podcasts.feedUrlInvalid", "A feed address is an absolute http or https address without a user name or password, at most 2048 characters.");

    /// <summary>The address guard refused the feed's address or one it redirected to (a private or local address).</summary>
    public static Error FeedAddressBlocked { get; } = Error.Forbidden(
        "podcasts.feedAddressBlocked", "The feed's address is not a public internet address.");

    /// <summary>The feed could not be fetched now; the refresh is tried again later.</summary>
    public static Error FeedUnavailable { get; } = Error.Unexpected("podcasts.feedUnavailable", "The feed cannot be fetched now.");

    /// <summary>The feed is larger than the limit.</summary>
    public static Error FeedTooLarge { get; } = Error.Unprocessable("podcasts.feedTooLarge", "The feed is larger than the server accepts.");

    /// <summary>The document is not well-formed XML, has a DTD, or is neither RSS nor Atom.</summary>
    public static Error FeedInvalid { get; } = Error.Unprocessable("podcasts.feedInvalid", "The document is not an RSS or Atom feed.");

    /// <summary>The feed has no title.</summary>
    public static Error FeedUntitled { get; } = Error.Unprocessable("podcasts.feedUntitled", "The feed has no title.");

    /// <summary>The library does not exist or is not a podcast library.</summary>
    public static Error NotAPodcastLibrary { get; } = Error.NotFound("podcasts.notAPodcastLibrary", "No podcast library has this ID.");

    /// <summary>The library follows this feed already.</summary>
    public static Error FeedExists { get; } = Error.Conflict("podcasts.feedExists", "The library follows this feed already.");

    /// <summary>No podcast has this ID.</summary>
    public static Error PodcastNotFound { get; } = Error.NotFound("podcasts.podcastNotFound", "No podcast has this ID.");
}
