// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Progress;

namespace Stratos.Sdk.Items;

/// <summary>
/// A media item as it appears in lists, rows, and search results: enough to draw a card and start playback.
/// </summary>
/// <remarks>
/// <see cref="MediaItemDetailDto"/> extends it with what the detail page needs. Members that do not
/// apply to an item's kind are omitted.
/// </remarks>
public record MediaItemSummaryDto
{
    /// <summary>The item's identifier on this server.</summary>
    public required Guid Id { get; init; }

    /// <summary>The library the item belongs to.</summary>
    public required Guid LibraryId { get; init; }

    /// <summary>The media type of the item's library.</summary>
    public required MediaType MediaType { get; init; }

    /// <summary>What the item is, for example a movie or an episode.</summary>
    public required ItemKind Kind { get; init; }

    /// <summary>The display title.</summary>
    public required string Title { get; init; }

    /// <summary>When the item was added to the library.</summary>
    public required DateTimeOffset DateAdded { get; init; }

    /// <summary>The item's images, at most one per <see cref="ImageType"/>.</summary>
    public IReadOnlyList<ImageInfoDto> Images { get; init => field = value ?? []; } = [];

    /// <summary>The item's identifiers at external metadata providers.</summary>
    public ExternalIdsDto ExternalIds { get; init => field = value ?? ExternalIdsDto.Empty; } = ExternalIdsDto.Empty;

    /// <summary>The item directly above this one: the season of an episode, the series of a season.</summary>
    public Guid? ParentId { get; init; }

    /// <summary>
    /// The plot summary or description. Lists carry it only where a screen shows it (the Home rows for the hero banner, CAPI-11);
    /// the detail page always does.
    /// </summary>
    public string? Overview { get; init; }

    /// <summary>
    /// The genres, in display order (CAPI-16). Lists carry them for the grouping and shuffle screens; omitted when the item has none
    /// there. The detail page always carries the member, empty when there are none.
    /// </summary>
    public IReadOnlyList<string>? Genres { get; init; }

    /// <summary>The first studio (films) or network (series), on lists (CAPI-16). Omitted when there is none.</summary>
    public string? Studio { get; init; }

    /// <summary>
    /// The age certification in the rating system of the asking account's country, for example <c>PG-13</c>, on lists (CAPI-16).
    /// Omitted when there is none.
    /// </summary>
    public string? OfficialRating { get; init; }

    /// <summary>The release year.</summary>
    public int? Year { get; init; }

    /// <summary>The running time, in milliseconds. Omitted for containers such as series and seasons.</summary>
    public long? DurationMs { get; init; }

    /// <summary>For a season or an episode: the series it belongs to.</summary>
    public Guid? SeriesId { get; init; }

    /// <summary>For a season or an episode: the title of the series.</summary>
    public string? SeriesTitle { get; init; }

    /// <summary>For a season or an episode: the season number. Zero is the specials season.</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>For an episode: its number inside the season.</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>The current profile's resume point and played state. Omitted when the profile never touched the item.</summary>
    public UserItemDataDto? UserData { get; init; }

    /// <summary>
    /// The names of the grouping folders the item lies below (<c>Korean</c>, <c>4K</c>), alphabetical. Omitted when there are none.
    /// </summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>
    /// <c>true</c> when the item's file is on a root that cannot be reached now (an unplugged drive, a NAS that is off):
    /// clients show it as unavailable and do not start playback. Omitted when the item is available.
    /// </summary>
    public bool? Unavailable { get; init; }
}
