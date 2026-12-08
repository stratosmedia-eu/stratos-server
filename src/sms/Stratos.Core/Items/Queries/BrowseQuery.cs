// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Items.Queries;

/// <summary>A list of items for a screen: a grid, a row, the episodes of a season, a search.</summary>
/// <remarks>
/// Every filter is optional and they combine with AND. Items of a library the profile may not see are never
/// returned (D-13); that is not a filter the caller can leave out.
/// </remarks>
public sealed record BrowseQuery
{
    /// <summary>Gets the profile asking: whose user data is attached and whose library access applies.</summary>
    public required Guid ProfileId { get; init; }

    /// <summary>Gets a library or an item whose contents are listed, or <see langword="null"/> for every visible library.</summary>
    public Guid? ParentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether everything below the parent is listed (a library's seasons and episodes
    /// too) instead of only its direct children. Without a parent, only top-level items are listed unless this is set.
    /// </summary>
    public bool Recursive { get; init; }

    /// <summary>Gets whether to include a film's playable parts in the list.</summary>
    public bool IncludeMovieParts { get; init; }

    /// <summary>Gets the kinds to list; empty for every kind.</summary>
    public IReadOnlyList<ItemKind> Kinds { get; init; } = [];

    /// <summary>Gets the identifiers to list; empty for no restriction.</summary>
    public IReadOnlyList<Guid> Ids { get; init; } = [];

    /// <summary>Gets the people of whom at least one must be credited on the item. An empty list skips this filter.</summary>
    public IReadOnlyList<Guid> PersonIds { get; init; } = [];

    /// <summary>Gets text the title contains, ignoring case; <see langword="null"/> for no restriction.</summary>
    public string? SearchTerm { get; init; }

    /// <summary>Gets whether text search also matches the names of people credited on an item.</summary>
    public bool SearchCreditNames { get; init; }

    /// <summary>Gets the number the parent has among its siblings (the season number for episodes); <see langword="null"/> for no restriction.</summary>
    public int? ParentIndexNumber { get; init; }

    /// <summary>
    /// Gets a value indicating whether only items the profile started and did not finish are listed: a stored position above
    /// zero and not played (PROG-02, "Continue watching").
    /// </summary>
    public bool Resumable { get; init; }

    /// <summary>Gets whether only played (<see langword="true"/>) or only not played (<see langword="false"/>) items are listed; <see langword="null"/> for both.</summary>
    public bool? Played { get; init; }

    /// <summary>Gets the folder tag the items must carry (ORG-02); names that differ in case or Unicode form are one tag. <see langword="null"/> for no restriction.</summary>
    public string? Tag { get; init; }

    /// <summary>Gets the genres of which an item must carry at least one (CAPI-05), matched ignoring case; empty for no restriction.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Gets the studio names to match (any one, case insensitive). An empty list is no studio filter.</summary>
    public IReadOnlyList<string> Studios { get; init; } = [];

    /// <summary>Gets the stored certification labels to match (any one, case insensitive). Empty skips the filter.</summary>
    public IReadOnlyList<string> OfficialRatings { get; init; } = [];

    /// <summary>Gets the provider and ID pairs, of which at least one must match. Empty skips the filter.</summary>
    public IReadOnlyList<BrowseProviderId> ProviderIds { get; init; } = [];

    /// <summary>Gets the earliest year an item may have (inclusive); <see langword="null"/> for no restriction. An item without a year never matches a year filter.</summary>
    public int? YearFrom { get; init; }

    /// <summary>Gets the latest year an item may have (inclusive); <see langword="null"/> for no restriction.</summary>
    public int? YearTo { get; init; }

    /// <summary>Gets the years of which an item must have one (the compat <c>Years</c> list); empty for no restriction. Combines with <see cref="YearFrom"/> and <see cref="YearTo"/> by AND.</summary>
    public IReadOnlyList<int> Years { get; init; } = [];

    /// <summary>Gets whether only items on the profile's list (<see langword="true"/>, PROG-06) or only items not on it (<see langword="false"/>) are listed; <see langword="null"/> for both.</summary>
    public bool? InWatchlist { get; init; }

    /// <summary>Gets the prefix and range filters on the folded sort title.</summary>
    public BrowseNameFilter NameFilter { get; init; }

    /// <summary>Gets the order; the identifier always breaks ties after the last key.</summary>
    public IReadOnlyList<BrowseSort> Sort { get; init; } = [];

    /// <summary>Gets the number of items to skip.</summary>
    public int StartIndex { get; init; }

    /// <summary>Gets the most items to return, or <see langword="null"/> for all of them.</summary>
    public int? Limit { get; init; }

    /// <summary>Gets whether to count all matching items before slicing the page.</summary>
    public bool IncludeTotalCount { get; init; } = true;

    /// <summary>Gets whether to load folder tags for the returned items.</summary>
    public bool IncludeFolderTags { get; init; } = true;
}
