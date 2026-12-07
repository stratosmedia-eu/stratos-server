// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Queries;

/// <summary>Reads the visible ancestry shared by the native and Jellyfin-compatible APIs.</summary>
public static class ItemAncestorsQuery
{
    /// <summary>Gets the nearest visible parents first and the item's visible library last.</summary>
    /// <param name="queries">The browse reads, scoped to the profile's content access.</param>
    /// <param name="id">The requested item or library view.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The chain, empty for a library view, or <see langword="null"/> for a missing or hidden target.</returns>
    public static async Task<ItemAncestors?> GetAsync(
        IItemBrowseQueries queries, Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(queries);
        var item = await queries.GetAsync(id, profileId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            var view = await queries.GetViewAsync(id, profileId, cancellationToken).ConfigureAwait(false);
            return view is null ? null : new([], null);
        }

        var parents = new List<BrowseItem>();
        var seen = new HashSet<Guid> { item.Id };
        var parentId = item.ParentId;
        while (parentId is { } parent && seen.Add(parent)
            && await queries.GetAsync(parent, profileId, cancellationToken).ConfigureAwait(false) is { } ancestor)
        {
            parents.Add(ancestor);
            parentId = ancestor.ParentId;
        }

        var library = await queries.GetViewAsync(item.LibraryId, profileId, cancellationToken).ConfigureAwait(false);
        if (library is null)
        {
            return null;
        }

        // The browse projection can include references to parents. Only the visible chain may supply them here.
        var visibleParents = parents.Select(parent => parent.Id).ToHashSet();
        return new ItemAncestors([.. parents.Select(parent => WithinChain(parent, visibleParents))], library);
    }

    private static BrowseItem WithinChain(BrowseItem item, HashSet<Guid> visibleParents)
    {
        if (item.ParentId is { } parent && !visibleParents.Contains(parent))
        {
            item = item with { ParentId = null, ParentIndexNumber = null };
        }

        if (item.SeriesId is { } series && !visibleParents.Contains(series))
        {
            item = item with { SeriesId = null, SeriesTitle = null };
        }

        if (item.SeasonId is { } season && !visibleParents.Contains(season))
        {
            item = item with { SeasonId = null, SeasonTitle = null };
        }

        return item;
    }
}

/// <summary>The visible parents of an item, nearest first, with its visible library.</summary>
/// <param name="Parents">The item's visible parents.</param>
/// <param name="Library">The item's library, or <see langword="null"/> for a library view's empty chain.</param>
public sealed record ItemAncestors(IReadOnlyList<BrowseItem> Parents, BrowseView? Library);
