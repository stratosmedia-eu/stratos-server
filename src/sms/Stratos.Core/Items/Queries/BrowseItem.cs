// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Items.Queries;

/// <summary>
/// An item as a screen needs it: its own fields, the series and season it belongs to, the counts of what it
/// contains, and the asking profile's progress. A read model; it is not loaded through the domain.
/// </summary>
public sealed record BrowseItem
{
    /// <summary>Gets the identifier.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the library the item is in.</summary>
    public required Guid LibraryId { get; init; }

    /// <summary>Gets the media type of the library.</summary>
    public required MediaType MediaType { get; init; }

    /// <summary>Gets the kind.</summary>
    public required ItemKind Kind { get; init; }

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the title the item is sorted by.</summary>
    public required string SortTitle { get; init; }

    /// <summary>Gets the parent item, if any.</summary>
    public Guid? ParentId { get; init; }

    /// <summary>Gets the year of release.</summary>
    public int? Year { get; init; }

    /// <summary>Gets the number of available files of a movie, including its first file.</summary>
    public int MoviePartCount { get; init; }

    /// <summary>Gets the duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the running time of the item's own file when it represents a stacked film.</summary>
    public long? FileDurationMs { get; init; }

    /// <summary>Gets the running time to use when playing the item's own file.</summary>
    public long? PlaybackDurationMs => MoviePartCount > 1 ? FileDurationMs : DurationMs;

    /// <summary>Gets the number among the siblings (the episode in its season, the season in its series).</summary>
    public int? IndexNumber { get; init; }

    /// <summary>Gets the last number of a file that holds a range of episodes.</summary>
    public int? IndexNumberEnd { get; init; }

    /// <summary>Gets the number the parent has among its siblings (the season number of an episode).</summary>
    public int? ParentIndexNumber { get; init; }

    /// <summary>Gets the series the item belongs to (set for a season and for an episode).</summary>
    public Guid? SeriesId { get; init; }

    /// <summary>Gets the title of the series.</summary>
    public string? SeriesTitle { get; init; }

    /// <summary>Gets the season the item belongs to (set for an episode in a season).</summary>
    public Guid? SeasonId { get; init; }

    /// <summary>Gets the title of the season.</summary>
    public string? SeasonTitle { get; init; }

    /// <summary>Gets the file extension of the item's file without the dot, lower case; <see langword="null"/> for an item without a file.</summary>
    public string? Container { get; init; }

    /// <summary>Gets the size of the item's file in bytes.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Gets the identifiers at metadata providers ("tmdb", "imdb").</summary>
    public IReadOnlyDictionary<string, string> ExternalIds { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets when the item was added.</summary>
    public required DateTimeOffset DateAdded { get; init; }

    /// <summary>Gets when the item last changed.</summary>
    public required DateTimeOffset DateModified { get; init; }

    /// <summary>Gets the number of items directly below a series (its seasons) or a season (its episodes); <see langword="null"/> for any other kind.</summary>
    public int? ChildCount { get; init; }

    /// <summary>Gets the number of episodes the profile has not played, for a series or a season; <see langword="null"/> for any other kind.</summary>
    public int? UnplayedCount { get; init; }

    /// <summary>Gets the profile's position in milliseconds, or <see langword="null"/> when the profile never played the item.</summary>
    public long? UserPositionMs { get; init; }

    /// <summary>Gets a value indicating whether the profile has played the item.</summary>
    public bool UserIsPlayed { get; init; }

    /// <summary>Gets the number of times the asking profile finished playback of the item.</summary>
    public int UserPlayCount { get; init; }

    /// <summary>Gets when the profile last played the item.</summary>
    public DateTimeOffset? UserLastPlayedAt { get; init; }

    /// <summary>Gets the profile's own star rating of the item in half stars (1 to 10, <c>ProfileRatingStars</c>), or <see langword="null"/> when it gave none.</summary>
    public int? UserRatingHalves { get; init; }

    /// <summary>Gets a value indicating whether the profile has marked the item as a favourite (GAPS #92).</summary>
    public bool UserIsFavorite { get; init; }

    /// <summary>Gets the certification for the profile (only when a single item is loaded).</summary>
    public string? Certification { get; init; }

    /// <summary>Gets the folder tags: the names of the grouping folders the item lies below (ORG-02), in alphabetical order.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets the streams of the item's file (only when a single item is loaded).</summary>
    public IReadOnlyList<MediaStreamDto> Streams { get; init; } = [];
}
