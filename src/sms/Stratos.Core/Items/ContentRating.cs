// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items;

/// <summary>
/// A certification of an item for one country, plus its normalized minimum age (DECISIONS.md D-13).
/// </summary>
/// <remarks>
/// The server keeps every certification it gets, one per country. Rating caps compare against
/// <see cref="MinimumAge"/>, so they work whichever country's system rated the item.
/// </remarks>
public sealed record ContentRating
{
    /// <summary>The largest number of characters in a certification.</summary>
    public const int MaxCertificationLength = 32;

    /// <summary>The highest minimum age any rating system uses.</summary>
    public const int MaxMinimumAge = 21;

    private ContentRating(string country, string certification, int? minimumAge)
    {
        Country = country;
        Certification = certification;
        MinimumAge = minimumAge;
    }

    /// <summary>Gets the country whose rating system issued the certification: an upper-case ISO 3166-1 alpha-2 code.</summary>
    public string Country { get; }

    /// <summary>Gets the certification exactly as the rating system writes it (<c>PG-13</c>, <c>FSK 12</c>).</summary>
    public string Certification { get; }

    /// <summary>
    /// Gets the youngest age the certification allows, in years. <c>null</c> when the certification
    /// has no age (refused classification, unknown label); such an item counts as unrated.
    /// </summary>
    public int? MinimumAge { get; }

    /// <summary>Creates a content rating.</summary>
    /// <param name="country">The two-letter country code. Case does not matter.</param>
    /// <param name="certification">The certification as the rating system writes it. Surrounding white space is removed.</param>
    /// <param name="minimumAge">The normalized minimum age in years, or <c>null</c> when the certification has none.</param>
    /// <returns>
    /// The rating, or <see cref="MediaItemErrors.RatingCountryInvalid"/>,
    /// <see cref="MediaItemErrors.RatingCertificationInvalid"/>, or <see cref="MediaItemErrors.RatingMinimumAgeInvalid"/>.
    /// </returns>
    public static Result<ContentRating> Create(string? country, string? certification, int? minimumAge)
    {
        var validCountry = DomainRules.NormalizeCountry(country);
        if (validCountry is null)
        {
            return MediaItemErrors.RatingCountryInvalid;
        }

        var validCertification = DomainRules.NormalizeText(certification, MaxCertificationLength);
        if (validCertification is null)
        {
            return MediaItemErrors.RatingCertificationInvalid;
        }

        return minimumAge is < 0 or > MaxMinimumAge
            ? MediaItemErrors.RatingMinimumAgeInvalid
            : new ContentRating(validCountry, validCertification, minimumAge);
    }
}
