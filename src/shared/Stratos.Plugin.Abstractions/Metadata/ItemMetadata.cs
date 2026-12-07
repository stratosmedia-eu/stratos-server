// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>
/// What one source knows about an item. Every value is optional: <c>null</c> or an empty list means
/// "I have nothing to say about this", never "clear it".
/// </summary>
/// <remarks>
/// <para>
/// The server merges the answers of several providers field by field, the provider with the lowest
/// priority number winning a field it has a value for. An enricher receives the merged result and returns
/// a changed copy (<c>metadata with { CommunityRating = 8.1 }</c>).
/// </para>
/// <para>
/// Equality compares the lists by reference, not by content; compare the lists themselves where it matters.
/// </para>
/// </remarks>
public sealed record ItemMetadata
{
    private double? _communityRating;

    /// <summary>Gets metadata without any value.</summary>
    public static ItemMetadata Empty { get; } = new();

    /// <summary>Gets the title in the requested language.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the title in the item's original language, when it differs from <see cref="Title"/>.</summary>
    public string? OriginalTitle { get; init; }

    /// <summary>Gets the title as it should be sorted ("Matrix, The"), when the source provides one.</summary>
    public string? SortTitle { get; init; }

    /// <summary>Gets the description of the item, as plain text.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets the short promotional line for the item, as plain text.</summary>
    public string? Tagline { get; init; }

    /// <summary>Gets the release year.</summary>
    public int? Year { get; init; }

    /// <summary>Gets the date of the first release or first broadcast.</summary>
    public DateOnly? PremiereDate { get; init; }

    /// <summary>Gets the running time in milliseconds, as the source states it. The probed file duration is separate.</summary>
    public long? RuntimeMs { get; init; }

    /// <summary>Gets the average score at the source, from 0 to 10.</summary>
    public double? CommunityRating
    {
        get => _communityRating;
        init
        {
            _communityRating = value is { } rating && double.IsFinite(rating) && rating is >= 0 and <= 10 ? rating : null;
        }
    }

    /// <summary>Gets the genres, in the requested language.</summary>
    public IReadOnlyList<string> Genres { get; init => field = value ?? []; } = [];

    /// <summary>Gets the last air date of a series.</summary>
    public DateOnly? LastAirDate { get; init; }

    /// <summary>Gets the series status as the server stores it: <c>continuing</c> or <c>ended</c>.</summary>
    public string? SeriesStatus { get; init; }

    /// <summary>Gets the ISO 639 code of the original language, in lower case.</summary>
    public string? OriginalLanguage { get; init; }

    /// <summary>Gets the source's popularity score, not negative.</summary>
    public double? Popularity { get; init; }

    /// <summary>Gets the number of votes behind <see cref="CommunityRating"/>.</summary>
    public int? VoteCount { get; init; }

    /// <summary>Gets the ISO 3166-1 alpha-2 codes of the production countries.</summary>
    public IReadOnlyList<string> ProductionCountries { get; init => field = value ?? []; } = [];

    /// <summary>Gets the production companies (studios) of the item, in the source's order.</summary>
    public IReadOnlyList<string> Studios { get; init => field = value ?? []; } = [];

    /// <summary>Gets the networks of a series, in the source's order.</summary>
    public IReadOnlyList<string> Networks { get; init => field = value ?? []; } = [];

    /// <summary>Gets the source's keywords. They are not the owner's labels.</summary>
    public IReadOnlyList<string> Keywords { get; init => field = value ?? []; } = [];

    /// <summary>Gets the content ratings, one per country the source knows.</summary>
    public IReadOnlyList<MetadataContentRating> ContentRatings { get; init => field = value ?? []; } = [];

    /// <summary>Gets the images the source offers.</summary>
    public IReadOnlyList<MetadataImage> Images { get; init => field = value ?? []; } = [];

    /// <summary>
    /// Gets the item's identifiers at outside services (keys as in <see cref="ExternalIdProviders"/>). A
    /// provider adds its own identifier here, so later runs can look the item up directly.
    /// </summary>
    public ExternalIdsDto ExternalIds { get; init => field = value ?? ExternalIdsDto.Empty; } = ExternalIdsDto.Empty;
}
