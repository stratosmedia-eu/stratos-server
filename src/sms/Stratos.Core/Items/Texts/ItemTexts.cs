// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Texts;

/// <summary>The texts a metadata provider delivered for an item (VID-07), as kept for the detail page.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Overview">The plot summary, if any.</param>
/// <param name="Tagline">The tagline, if any.</param>
/// <param name="OriginalTitle">The title in the original language, when it differs from the item's title.</param>
/// <param name="CommunityRating">The community rating from 0 to 10, if any.</param>
/// <param name="Genres">The genres in display order.</param>
/// <param name="Source">The provider the texts came from (<c>local</c>, <c>tmdb</c>).</param>
/// <param name="FetchedAt">When they were fetched; the 6-month refresh of VID-02.5 reads it.</param>
public sealed record ItemTexts(
    Guid ItemId,
    string? Overview,
    string? Tagline,
    string? OriginalTitle,
    double? CommunityRating,
    IReadOnlyList<string> Genres,
    string Source,
    DateTimeOffset FetchedAt);
