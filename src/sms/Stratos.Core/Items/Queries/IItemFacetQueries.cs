// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Items.Queries;

/// <summary>
/// The read side of the facets of video items (CAPI-16): the genre list a client groups by, and the genres, studio and
/// official rating shown on list items. Every method applies the visibility filter of the profile (DECISIONS.md D-13).
/// </summary>
public interface IItemFacetQueries
{
    /// <summary>Pages names from stored studio metadata on visible items.</summary>
    /// <param name="query">The item filters and the requested window of studio names.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The names with visible item counts and the total number of names when requested.</returns>
    Task<(IReadOnlyList<StudioCount> Items, int TotalCount)> ListStudiosAsync(StudioBrowseQuery query, CancellationToken cancellationToken = default);

    /// <summary>Lists the genres of the items the profile may see, with how many items carry each.</summary>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="libraryId">Only this library, or <see langword="null"/> for every video library the profile may see.</param>
    /// <param name="kinds">Only items of these kinds, or empty for every kind.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The genres by name; a genre that exists only on items the profile may not see is not listed.</returns>
    Task<IReadOnlyList<GenreCount>> ListGenresAsync(Guid profileId, Guid? libraryId, IReadOnlyCollection<ItemKind> kinds, CancellationToken cancellationToken = default);

    /// <summary>Lists what a filter sheet offers below a parent (CAPI-05.3): the genres, years and official ratings present.</summary>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="parentId">A library or an item whose contents are looked at (everything below it), or <see langword="null"/> for every library the profile may see.</param>
    /// <param name="kinds">Only items of these kinds, or empty for every kind.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The genres by name with counts, the years newest first, and the certifications as written, sorted; only items the profile may see count.</returns>
    Task<ItemFilterFacets> ListFiltersAsync(Guid profileId, Guid? parentId, IReadOnlyCollection<ItemKind> kinds, CancellationToken cancellationToken = default);

    /// <summary>Gets the genres, studio and official rating of several items with three queries, however many items there are.</summary>
    /// <param name="profileId">The profile asking; its country picks the official rating.</param>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The facets by item id; an item with none of them is not in it.</returns>
    Task<IReadOnlyDictionary<Guid, ItemFacets>> GetFacetsAsync(Guid profileId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);
}

/// <summary>A genre and the number of visible items that carry it.</summary>
/// <param name="Name">The genre name as stored.</param>
/// <param name="ItemCount">The number of items.</param>
public readonly record struct GenreCount(string Name, int ItemCount);

/// <summary>The genres, studio and official rating of one item; a missing part is empty or <see langword="null"/>.</summary>
/// <param name="Genres">The genres in display order.</param>
/// <param name="Studio">The first studio (films) or network (series).</param>
/// <param name="OfficialRating">The certification for the profile's country, as written (<c>PG-13</c>).</param>
public sealed record ItemFacets(IReadOnlyList<string> Genres, string? Studio, string? OfficialRating);

/// <summary>The values a filter sheet offers below a parent.</summary>
/// <param name="Genres">The genres with the number of items that carry each.</param>
/// <param name="Years">The years present, newest first.</param>
/// <param name="OfficialRatings">The certifications present, as written, sorted.</param>
public sealed record ItemFilterFacets(IReadOnlyList<GenreCount> Genres, IReadOnlyList<int> Years, IReadOnlyList<string> OfficialRatings);
