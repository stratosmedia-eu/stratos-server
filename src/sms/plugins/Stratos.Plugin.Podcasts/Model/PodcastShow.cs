// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Model;

/// <summary>
/// What only a podcast has, beside its item (<c>media_items</c>, kind <c>podcast</c>): its feed, what the feed says about
/// the show, and the state of its refreshes.
/// </summary>
/// <param name="ShowId">The podcast's item.</param>
/// <param name="LibraryId">The podcast library it is in.</param>
/// <param name="FeedUrl">The feed's address, as added (absolute http or https).</param>
public sealed record PodcastShow(Guid ShowId, Guid LibraryId, Uri FeedUrl)
{
    /// <summary>Gets the author or publisher, or <c>null</c>.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the description as plain text, or <c>null</c>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the language (BCP 47), or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the address of the show's web page, or <c>null</c>.</summary>
    public Uri? Link { get; init; }

    /// <summary>Gets the address of the show's image, or <c>null</c>.</summary>
    public Uri? ImageUrl { get; init; }

    /// <summary>Gets whether the feed marks the show explicit, or <c>null</c>.</summary>
    public bool? IsExplicit { get; init; }

    /// <summary>Gets the validator of the last fetched copy, sent as <c>If-None-Match</c>, or <c>null</c>.</summary>
    public string? ETag { get; init; }

    /// <summary>Gets the date of the last fetched copy as the server gave it, sent as <c>If-Modified-Since</c>, or <c>null</c>.</summary>
    public string? LastModified { get; init; }

    /// <summary>Gets when the feed was last fetched successfully (also when it had not changed), or <c>null</c>.</summary>
    public DateTimeOffset? LastRefreshedAt { get; init; }

    /// <summary>Gets when the feed is due to be refreshed.</summary>
    public DateTimeOffset NextRefreshAt { get; init; }

    /// <summary>Gets how many refreshes in a row have failed.</summary>
    public int FailureCount { get; init; }

    /// <summary>Gets the error code of the last failed refresh, or <c>null</c> after a success.</summary>
    public string? LastError { get; init; }
}
