// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Model;

/// <summary>
/// What only a podcast episode has, beside its item (<c>media_items</c>, kind <c>podcastEpisode</c>, child of the
/// podcast): the feed's identifier for it and its file at the publisher.
/// </summary>
/// <param name="EpisodeId">The episode's item.</param>
/// <param name="LibraryId">The library.</param>
/// <param name="ShowId">The podcast's item.</param>
/// <param name="FeedGuid">The feed's identifier of the episode, unique within the podcast.</param>
/// <param name="EnclosureUrl">The address of the file at the publisher.</param>
public sealed record PodcastEpisode(Guid EpisodeId, Guid LibraryId, Guid ShowId, string FeedGuid, Uri EnclosureUrl)
{
    /// <summary>Gets the MIME type the feed gives for the file, or <c>null</c>.</summary>
    public string? EnclosureType { get; init; }

    /// <summary>Gets the size the feed gives for the file, in bytes, or <c>null</c>.</summary>
    public long? EnclosureLength { get; init; }

    /// <summary>Gets when it was published, in UTC, or <c>null</c>.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>Gets the season number, or <c>null</c>.</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>Gets the episode number, or <c>null</c>.</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>Gets what kind of episode it is.</summary>
    public EpisodeType EpisodeType { get; init; } = EpisodeType.Full;

    /// <summary>Gets whether the feed marks it explicit, or <c>null</c>.</summary>
    public bool? IsExplicit { get; init; }

    /// <summary>Gets the description as plain text, or <c>null</c>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the address of its web page, or <c>null</c>.</summary>
    public Uri? Link { get; init; }

    /// <summary>Gets the address of its own image, or <c>null</c>.</summary>
    public Uri? ImageUrl { get; init; }
}
