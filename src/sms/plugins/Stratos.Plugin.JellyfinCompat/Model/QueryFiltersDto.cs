// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The answer of <c>/Items/Filters</c> (Jellyfin's <c>QueryFiltersLegacy</c>): what a filter sheet offers.</summary>
/// <param name="Genres">The genre names.</param>
/// <param name="Tags">The tags; Stratos lists none here.</param>
/// <param name="OfficialRatings">The certifications.</param>
/// <param name="Years">The years, newest first.</param>
internal sealed record QueryFiltersLegacyDto(IReadOnlyList<string> Genres, IReadOnlyList<string> Tags, IReadOnlyList<string> OfficialRatings, IReadOnlyList<int> Years);

/// <summary>The answer of <c>/Items/Filters2</c> (Jellyfin's <c>QueryFilters</c>).</summary>
/// <param name="Genres">The genres with their identifiers.</param>
/// <param name="Tags">The tags; Stratos lists none here.</param>
internal sealed record QueryFiltersDto(IReadOnlyList<NameGuidPairDto> Genres, IReadOnlyList<string> Tags);

/// <summary>A name with an identifier.</summary>
/// <param name="Name">The name.</param>
/// <param name="Id">The identifier.</param>
internal sealed record NameGuidPairDto(string Name, Guid Id);
