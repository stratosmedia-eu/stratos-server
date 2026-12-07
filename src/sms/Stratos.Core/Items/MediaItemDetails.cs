// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items;

/// <summary>
/// The details of an item that a metadata provider or the owner gives (VID-08.1): the air and release dates,
/// the series status, the original language, the edition, the popularity and vote count, and the lists of
/// production countries, studios, networks and keywords. A value object; <see cref="MediaItem"/> carries it.
/// </summary>
/// <remarks>
/// Every member is optional. Studios and networks keep the provider's order; countries and keywords are sets and
/// are sorted. Keywords are the provider's words, not the owner's labels (VID-08 design note, section 1).
/// </remarks>
public sealed record MediaItemDetails
{
    /// <summary>The largest number of characters in a studio, network, keyword or edition.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The largest number of studios, networks or keywords an item keeps.</summary>
    public const int MaxListLength = 100;

    private MediaItemDetails()
    {
    }

    /// <summary>Gets the details with nothing set.</summary>
    public static MediaItemDetails Empty { get; } = new();

    /// <summary>Gets the release date of a film, or <c>null</c> when unknown.</summary>
    public DateOnly? ReleaseDate { get; private init; }

    /// <summary>Gets the first air date of a series, or <c>null</c> when unknown. Never after <see cref="LastAirDate"/>.</summary>
    public DateOnly? FirstAirDate { get; private init; }

    /// <summary>Gets the last air date of a series, or <c>null</c> when unknown.</summary>
    public DateOnly? LastAirDate { get; private init; }

    /// <summary>Gets the air date of an episode, or <c>null</c> when unknown.</summary>
    public DateOnly? EpisodeAirDate { get; private init; }

    /// <summary>Gets the series status: <c>continuing</c> or <c>ended</c>, or <c>null</c> when unknown or not a series.</summary>
    public string? SeriesStatus { get; private init; }

    /// <summary>Gets the original language as a lower-case ISO 639 code (<c>en</c>, <c>ja</c>), or <c>null</c>.</summary>
    public string? OriginalLanguage { get; private init; }

    /// <summary>Gets the label of a version, such as <c>Director's Cut</c>, or <c>null</c>.</summary>
    public string? Edition { get; private init; }

    /// <summary>Gets the provider's popularity score, not negative, or <c>null</c>.</summary>
    public double? Popularity { get; private init; }

    /// <summary>Gets the number of votes behind the community rating, not negative, or <c>null</c>.</summary>
    public int? VoteCount { get; private init; }

    /// <summary>Gets the ISO 3166-1 alpha-2 codes of the countries the production was made in, sorted.</summary>
    public IReadOnlyList<string> ProductionCountries { get; private init; } = [];

    /// <summary>Gets the studios of a film, in the provider's order.</summary>
    public IReadOnlyList<string> Studios { get; private init; } = [];

    /// <summary>Gets the networks of a series, in the provider's order.</summary>
    public IReadOnlyList<string> Networks { get; private init; } = [];

    /// <summary>Gets the provider's keywords, distinct, sorted.</summary>
    public IReadOnlyList<string> Keywords { get; private init; } = [];

    /// <summary>Creates a set of details from values that came from a provider or from storage.</summary>
    /// <param name="releaseDate">The release date of a film.</param>
    /// <param name="firstAirDate">The first air date of a series. Not after <paramref name="lastAirDate"/>.</param>
    /// <param name="lastAirDate">The last air date of a series.</param>
    /// <param name="seriesStatus"><c>continuing</c> or <c>ended</c>. Blank counts as none.</param>
    /// <param name="originalLanguage">A two- or three-letter ISO 639 code. Blank counts as none; it is converted to lower case.</param>
    /// <param name="edition">The label of a version. Blank counts as none.</param>
    /// <param name="popularity">The popularity score, not negative.</param>
    /// <param name="voteCount">The number of votes, not negative.</param>
    /// <param name="productionCountries">The ISO 3166-1 alpha-2 codes. Converted to upper case; duplicates are dropped.</param>
    /// <param name="studios">The studios. Blank entries are dropped.</param>
    /// <param name="networks">The networks. Blank entries are dropped.</param>
    /// <param name="keywords">The keywords. Blank entries and duplicates are dropped.</param>
    /// <param name="episodeAirDate">The air date of an episode.</param>
    /// <returns>The details, or one of the errors in <see cref="MediaItemErrors"/>.</returns>
    public static Result<MediaItemDetails> Create(
        DateOnly? releaseDate = null,
        DateOnly? firstAirDate = null,
        DateOnly? lastAirDate = null,
        string? seriesStatus = null,
        string? originalLanguage = null,
        string? edition = null,
        double? popularity = null,
        int? voteCount = null,
        IEnumerable<string>? productionCountries = null,
        IEnumerable<string>? studios = null,
        IEnumerable<string>? networks = null,
        IEnumerable<string>? keywords = null,
        DateOnly? episodeAirDate = null)
    {
        var status = string.IsNullOrWhiteSpace(seriesStatus) ? null : seriesStatus.Trim();
        if (status is not null and not ("continuing" or "ended"))
        {
            return MediaItemErrors.SeriesStatusInvalid;
        }

        var language = string.IsNullOrWhiteSpace(originalLanguage) ? null : originalLanguage.Trim().ToLowerInvariant();
        if (language is not null && !(language.Length is 2 or 3 && language.All(char.IsAsciiLetterLower)))
        {
            return MediaItemErrors.OriginalLanguageInvalid;
        }

        var label = string.IsNullOrWhiteSpace(edition) ? null : edition.Trim();
        if (label is not null && DomainRules.NormalizeText(label, MaxNameLength) is null)
        {
            return MediaItemErrors.EditionInvalid;
        }

        if (firstAirDate is { } first && lastAirDate is { } last && last < first)
        {
            return MediaItemErrors.AirDatesInvalid;
        }

        if (popularity is { } score && (!double.IsFinite(score) || score < 0))
        {
            return MediaItemErrors.PopularityInvalid;
        }

        if (voteCount < 0)
        {
            return MediaItemErrors.VoteCountInvalid;
        }

        var countries = Distinct(productionCountries, country => country.Trim().ToUpperInvariant());
        if (countries.Any(country => !(country.Length == 2 && country.All(char.IsAsciiLetterUpper))))
        {
            return MediaItemErrors.CountryInvalid;
        }

        // Sets are kept in ordinal order, so every provider returns them the same way whatever its collation.
        countries.Sort(StringComparer.Ordinal);

        var studioNames = Names(studios);
        var networkNames = Names(networks);
        var keywordNames = Distinct(keywords, keyword => keyword.Trim());
        keywordNames.Sort(StringComparer.Ordinal);
        if (studioNames is null || networkNames is null || keywordNames is null
            || studioNames.Count > MaxListLength || networkNames.Count > MaxListLength || keywordNames.Count > MaxListLength)
        {
            return MediaItemErrors.DetailListInvalid;
        }

        return new MediaItemDetails
        {
            ReleaseDate = releaseDate,
            FirstAirDate = firstAirDate,
            LastAirDate = lastAirDate,
            EpisodeAirDate = episodeAirDate,
            SeriesStatus = status,
            OriginalLanguage = language,
            Edition = label,
            Popularity = popularity,
            VoteCount = voteCount,
            ProductionCountries = countries,
            Studios = studioNames.ToArray(),
            Networks = networkNames.ToArray(),
            Keywords = keywordNames,
        };
    }

    private static List<string> Distinct(IEnumerable<string>? values, Func<string, string> normalize)
    {
        var result = new List<string>();
        foreach (var value in values ?? [])
        {
            var item = normalize(value ?? string.Empty);
            if (item.Length > 0 && !result.Contains(item, StringComparer.Ordinal))
            {
                result.Add(item);
            }
        }

        return result;
    }

    private static List<string>? Names(IEnumerable<string>? values)
    {
        var result = new List<string>();
        foreach (var value in values ?? [])
        {
            var name = value?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                continue;
            }

            if (DomainRules.NormalizeText(name, MaxNameLength) is null)
            {
                return null;
            }

            result.Add(name);
        }

        return result;
    }
}
