// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>A podcast feed as <see cref="PodcastFeedParser"/> read it: the show and its playable episodes.</summary>
/// <param name="Title">The show's title.</param>
public sealed record ParsedFeed(string Title)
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

    /// <summary>Gets how long the feed asks to be cached (RSS <c>ttl</c>), or <c>null</c>.</summary>
    public TimeSpan? TimeToLive { get; init; }

    /// <summary>Gets the episodes with a playable file, newest first as the feed lists them, without duplicate identifiers.</summary>
    public IReadOnlyList<ParsedEpisode> Episodes { get; init; } = [];
}
