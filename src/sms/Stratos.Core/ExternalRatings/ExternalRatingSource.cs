// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.ExternalRatings;

/// <summary>The outside services an item can carry a rating from (VID-08.3a).</summary>
public enum ExternalRatingSource
{
    /// <summary>TMDb's rating, out of 10 (the community rating of the item's texts is kept separately).</summary>
    Tmdb,

    /// <summary>IMDb's rating, out of 10.</summary>
    Imdb,

    /// <summary>Rotten Tomatoes' critics score, out of 100.</summary>
    RottenTomatoesCritics,

    /// <summary>Rotten Tomatoes' audience score, out of 100.</summary>
    RottenTomatoesAudience,

    /// <summary>Metacritic's score, out of 100.</summary>
    Metacritic,
}
