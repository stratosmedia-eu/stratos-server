// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>The ratings OMDb gives for one title; a missing rating is <c>null</c>.</summary>
/// <param name="ImdbRating">The IMDb rating, out of 10.</param>
/// <param name="ImdbVotes">The IMDb vote count.</param>
/// <param name="RottenTomatoes">The Rotten Tomatoes critics score, out of 100.</param>
/// <param name="Metascore">The Metacritic score, out of 100.</param>
internal sealed record OmdbTitle(double? ImdbRating, int? ImdbVotes, double? RottenTomatoes, double? Metascore)
{
    /// <summary>The answer for no title: OMDb does not know it, or no key is stored. Nothing is stored for it.</summary>
    public static OmdbTitle None { get; } = new(null, null, null, null);
}
