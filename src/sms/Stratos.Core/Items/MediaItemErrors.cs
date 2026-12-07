// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items;

/// <summary>The errors of items and their value objects. Codes start with <c>mediaItem.</c>.</summary>
public static class MediaItemErrors
{
    /// <summary>Gets the error for a title that is empty, too long, or contains control characters.</summary>
    public static Error TitleInvalid { get; } = Error.Validation(
        "mediaItem.titleInvalid",
        $"A title has 1 to {MediaItem.MaxTitleLength} characters and no control characters.");

    /// <summary>Gets the error for a sort title that is empty, too long, or contains control characters.</summary>
    public static Error SortTitleInvalid { get; } = Error.Validation(
        "mediaItem.sortTitleInvalid",
        $"A sort title has 1 to {MediaItem.MaxTitleLength} characters and no control characters.");

    /// <summary>Gets the error for a year outside 1 to 9999.</summary>
    public static Error YearInvalid { get; } = Error.Validation(
        "mediaItem.yearInvalid",
        "A year is between 1 and 9999.");

    /// <summary>Gets the error for a path that is not a clean path relative to its root.</summary>
    public static Error PathInvalid { get; } = Error.Validation(
        "mediaItem.pathInvalid",
        "An item path is relative to its root and uses '/' between segments, without empty, '.' or '..' segments.");

    /// <summary>Gets the error for a path that another item in the same root already has.</summary>
    public static Error PathTaken { get; } = Error.Conflict(
        "mediaItem.pathTaken",
        "Another item already has this path.");

    /// <summary>Gets the error for a negative duration.</summary>
    public static Error DurationInvalid { get; } = Error.Validation(
        "mediaItem.durationInvalid",
        "A duration cannot be negative.");

    /// <summary>Gets the error for a negative index number, or an end number below the start.</summary>
    public static Error IndexNumberInvalid { get; } = Error.Validation(
        "mediaItem.indexNumberInvalid",
        "An index number cannot be negative, and a range cannot end before it starts.");

    /// <summary>Gets the error for an external ID whose provider key or value is malformed, or whose provider appears twice.</summary>
    public static Error ExternalIdInvalid { get; } = Error.Validation(
        "mediaItem.externalIdInvalid",
        "An external ID has a lower-case provider key (letters, digits, '.', '-', '_'), used once, and a value without control characters.");

    /// <summary>Gets the error for a rating country that is not a two-letter code.</summary>
    public static Error RatingCountryInvalid { get; } = Error.Validation(
        "mediaItem.ratingCountryInvalid",
        "A rating country is a two-letter ISO 3166-1 code.");

    /// <summary>Gets the error for a certification that is empty, too long, or contains control characters.</summary>
    public static Error RatingCertificationInvalid { get; } = Error.Validation(
        "mediaItem.ratingCertificationInvalid",
        $"A certification has 1 to {ContentRating.MaxCertificationLength} characters and no control characters.");

    /// <summary>Gets the error for a normalized minimum age outside the supported range.</summary>
    public static Error RatingMinimumAgeInvalid { get; } = Error.Validation(
        "mediaItem.ratingMinimumAgeInvalid",
        $"A minimum age is between 0 and {ContentRating.MaxMinimumAge}.");

    /// <summary>Gets the error for an item with two content ratings for the same country.</summary>
    public static Error RatingDuplicateCountry { get; } = Error.Validation(
        "mediaItem.ratingDuplicateCountry",
        "An item has at most one content rating per country.");

    /// <summary>Gets the error for a series status that is not continuing or ended.</summary>
    public static Error SeriesStatusInvalid { get; } = Error.Validation(
        "mediaItem.seriesStatusInvalid",
        "A series status is continuing or ended.");

    /// <summary>Gets the error for an original language that is not a two- or three-letter ISO 639 code.</summary>
    public static Error OriginalLanguageInvalid { get; } = Error.Validation(
        "mediaItem.originalLanguageInvalid",
        "An original language is a two- or three-letter lower-case ISO 639 code.");

    /// <summary>Gets the error for an edition that is too long or contains control characters.</summary>
    public static Error EditionInvalid { get; } = Error.Validation(
        "mediaItem.editionInvalid",
        $"An edition has 1 to {MediaItemDetails.MaxNameLength} characters and no control characters.");

    /// <summary>Gets the error for a last air date before the first air date.</summary>
    public static Error AirDatesInvalid { get; } = Error.Validation(
        "mediaItem.airDatesInvalid",
        "The last air date is not before the first air date.");

    /// <summary>Gets the error for a popularity that is negative or not a finite number.</summary>
    public static Error PopularityInvalid { get; } = Error.Validation(
        "mediaItem.popularityInvalid",
        "A popularity is a finite number, not negative.");

    /// <summary>Gets the error for a vote count that is negative.</summary>
    public static Error VoteCountInvalid { get; } = Error.Validation(
        "mediaItem.voteCountInvalid",
        "A vote count is not negative.");

    /// <summary>Gets the error for a production country that is not an ISO 3166-1 alpha-2 code.</summary>
    public static Error CountryInvalid { get; } = Error.Validation(
        "mediaItem.countryInvalid",
        "A production country is a two-letter ISO 3166-1 code.");

    /// <summary>Gets the error for a studio, network or keyword that is too long, or a list with too many entries.</summary>
    public static Error DetailListInvalid { get; } = Error.Validation(
        "mediaItem.detailListInvalid",
        $"A studio, network or keyword has at most {MediaItemDetails.MaxNameLength} characters, and a list has at most {MediaItemDetails.MaxListLength} entries.");

    /// <summary>Creates the error for an item that does not exist, or that the profile may not see.</summary>
    /// <param name="itemId">The identifier that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid itemId) => Error.NotFound(
        "mediaItem.notFound",
        $"No item exists with ID '{itemId}'.");
}
