// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>One episode as a feed lists it, cleaned: text without markup, addresses absolute http(s) only.</summary>
/// <param name="FeedGuid">The feed's identifier of the episode (its <c>guid</c> or Atom <c>id</c>; else the enclosure address).</param>
/// <param name="Title">The title.</param>
/// <param name="EnclosureUrl">The address of the audio or video file.</param>
public sealed record ParsedEpisode(string FeedGuid, string Title, Uri EnclosureUrl)
{
    /// <summary>Gets the description as plain text, or <c>null</c>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets when it was published, in UTC, or <c>null</c>.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>Gets the MIME type the feed gives for the file (<c>audio/mpeg</c>), or <c>null</c>.</summary>
    public string? EnclosureType { get; init; }

    /// <summary>Gets the size the feed gives for the file, in bytes, or <c>null</c>.</summary>
    public long? EnclosureLength { get; init; }

    /// <summary>Gets the running time in milliseconds, or <c>null</c>.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the season number, or <c>null</c>.</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>Gets the episode number, or <c>null</c>.</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>Gets what kind of episode it is.</summary>
    public EpisodeType EpisodeType { get; init; } = EpisodeType.Full;

    /// <summary>Gets whether the feed marks it explicit, or <c>null</c>.</summary>
    public bool? IsExplicit { get; init; }

    /// <summary>Gets the address of its web page, or <c>null</c>.</summary>
    public Uri? Link { get; init; }

    /// <summary>Gets the address of its own image, or <c>null</c>.</summary>
    public Uri? ImageUrl { get; init; }
}
