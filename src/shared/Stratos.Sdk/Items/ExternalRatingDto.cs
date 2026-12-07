// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>A rating of an item from an outside service, with the scale its source uses (VID-08.3a).</summary>
/// <param name="Source">The source: <c>tmdb</c>, <c>imdb</c>, <c>rotten_tomatoes_critics</c>, <c>rotten_tomatoes_audience</c> or <c>metacritic</c>.</param>
/// <param name="Value">The rating, from 0 up to <paramref name="Scale"/>.</param>
/// <param name="Scale">The top of the scale: 10 for TMDb and IMDb, 100 for the others.</param>
/// <param name="VoteCount">How many votes the rating counts, when the source says.</param>
public sealed record ExternalRatingDto(string Source, double Value, double Scale, int? VoteCount = null);
