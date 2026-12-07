// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>The values a filter sheet offers below a parent (CAPI-05): what <c>GET /api/v1/items/filters</c> answers.</summary>
/// <param name="Genres">The genres present, by name, with how many visible items carry each.</param>
/// <param name="Years">The years present, newest first.</param>
/// <param name="OfficialRatings">The certifications present for the items, as written, sorted.</param>
public sealed record ItemFiltersDto(IReadOnlyList<ItemGenreDto> Genres, IReadOnlyList<int> Years, IReadOnlyList<string> OfficialRatings);
