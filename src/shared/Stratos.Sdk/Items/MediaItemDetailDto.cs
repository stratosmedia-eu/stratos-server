// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Sdk.Items;

/// <summary>
/// A media item with everything its detail page shows. Returned by <c>GET /api/v1/items/{id}</c>.
/// </summary>
public sealed record MediaItemDetailDto : MediaItemSummaryDto
{
    /// <summary>The title in the original language, when it differs from the display title.</summary>
    public string? OriginalTitle { get; init; }

    /// <summary>The tagline.</summary>
    public string? Tagline { get; init; }

    /// <summary>The date of first release or first airing.</summary>
    public DateOnly? ReleaseDate { get; init; }

    /// <summary>
    /// The age certification as text in the rating system of the account's country, for example
    /// <c>PG-13</c> or <c>FSK 12</c> (DECISIONS.md D-13).
    /// </summary>
    public string? Certification { get; init; }

    /// <summary>The certification as a minimum age in years.</summary>
    public int? MinimumAge { get; init; }

    /// <summary>The community rating, from 0 to 10.</summary>
    public double? CommunityRating { get; init; }

    /// <summary>For a series or a season: the number of items directly below it.</summary>
    public int? ChildCount { get; init; }

    /// <summary>The container format of the file, for example <c>mkv</c>. Omitted for items without a file.</summary>
    public string? Container { get; init; }

    /// <summary>The size of the file, in bytes.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>The overall bitrate of the file, in bits per second.</summary>
    public long? Bitrate { get; init; }

    /// <summary>The cast and crew: actors in billing order, then directors and writers. Empty until the metadata provider has found them (VID-07).</summary>
    public IReadOnlyList<PersonDto> People { get; init => field = value ?? []; } = [];

    /// <summary>The playable files of a stacked film, in playing order. Empty for a single file.</summary>
    public IReadOnlyList<MediaPartDto> Parts { get; init => field = value ?? []; } = [];

    /// <summary>The video, audio, and subtitle streams of the file. Empty for items without a file.</summary>
    public IReadOnlyList<MediaStreamDto> Streams { get; init => field = value ?? []; } = [];

    /// <summary>
    /// The audio and subtitle tracks per version, short form of <see cref="Streams"/> (CAPI-18). Omitted for items without
    /// probe data.
    /// </summary>
    public IReadOnlyList<MediaVersionSummaryDto>? Versions { get; init; }

    /// <summary>The first air date of a series.</summary>
    public DateOnly? FirstAirDate { get; init; }

    /// <summary>The last air date of a series.</summary>
    public DateOnly? LastAirDate { get; init; }

    /// <summary>The series status: <c>continuing</c> or <c>ended</c>.</summary>
    public string? SeriesStatus { get; init; }

    /// <summary>The original language, as a lower-case ISO 639 code.</summary>
    public string? OriginalLanguage { get; init; }

    /// <summary>The label of a version, such as <c>Director's Cut</c>, set by the owner.</summary>
    public string? Edition { get; init; }

    /// <summary>The provider's popularity score.</summary>
    public double? Popularity { get; init; }

    /// <summary>The number of votes behind <see cref="CommunityRating"/>.</summary>
    public int? VoteCount { get; init; }

    /// <summary>The ISO 3166-1 alpha-2 codes of the production countries, sorted. Omitted when there are none.</summary>
    public IReadOnlyList<string>? ProductionCountries { get; init; }

    /// <summary>The studios (films), in the provider's order. Omitted when there are none.</summary>
    public IReadOnlyList<string>? Studios { get; init; }

    /// <summary>The networks (series), in the provider's order. Omitted when there are none.</summary>
    public IReadOnlyList<string>? Networks { get; init; }

    /// <summary>The provider's keywords, sorted. They are not the owner's labels. Omitted when there are none.</summary>
    public IReadOnlyList<string>? Keywords { get; init; }

    /// <summary>The ratings from outside services, one per source (VID-08.3a).</summary>
    public IReadOnlyList<ExternalRatingDto> ExternalRatings { get; init => field = value ?? []; } = [];

    /// <summary>The stars the requesting profile gave the item (VID-08.5a); omitted when it has not rated it.</summary>
    public double? MyRating { get; init; }
}
