// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items.Queries;
using Stratos.Core.Server;
using Stratos.Core.Trickplay;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Paging;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>
/// Collections in the Jellyfin apps (COLL-04): they are <c>BoxSet</c> items, listed under a "Collections" view
/// (<c>CollectionType</c> <c>boxsets</c>), opened with <c>ParentId</c>, and shown in place of their titles in a library that
/// collapses collections (COLL-03), as the apps ask with <c>CollapseBoxSetItems</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>When a library list collapses.</b> The library's own switch must be on and the app must not have sent
/// <c>CollapseBoxSetItems=false</c> (the owner's switch decides, the app can opt out, never in). Only a plain list is collapsed:
/// by name (the default order), ascending, from <c>ParentId</c> = a library, without a search, ids, or other filters, and only when it asks
/// for films (and series, where the library holds series); any other request is answered as before, with every title.
/// </para>
/// <para>
/// <b>Inside a collection</b> the titles come in the collection's order (release or by hand), whatever order the app asks for.
/// Collections of a profile (D-14) are listed like server collections; a collection with no title the profile may see does not exist for it.
/// </para>
/// </remarks>
/// <param name="collections">Lists collections the profile may see.</param>
/// <param name="settings">The library switches and the artwork of collections.</param>
/// <param name="libraryItems">The native library list, which already collapses (COLL-03.1).</param>
/// <param name="browse">Loads items by id.</param>
/// <param name="server">The server's id.</param>
/// <param name="trickplay">Reads sprites when the client requests the field on collection members.</param>
internal sealed class CollectionBrowser(
    ICollectionQueries collections,
    ICollectionAutomationStore settings,
    IMediaItemQueries libraryItems,
    IItemBrowseQueries browse,
    IServerDescription server,
    ITrickplayReader trickplay)
{
    private const int PageSize = PageRequest.MaxPageSize;

    /// <summary>Gets the id of the "Collections" view: the same for every profile of this server, and not the id of anything else.</summary>
    public Guid ViewId => new(SHA256.HashData(Encoding.UTF8.GetBytes(server.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture) + ":collections"))[..16]);

    /// <summary>Tells whether the profile sees any collection, which makes the "Collections" view appear.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when at least one collection is listed for it.</returns>
    public async Task<bool> HasCollectionsAsync(Guid profileId, CancellationToken cancellationToken) =>
        (await collections.ListAsync(profileId, false, new PageRequest(1, 1), cancellationToken).ConfigureAwait(false)).TotalItems > 0;

    /// <summary>Maps one collection for <c>GET /Items/{id}</c>.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The BoxSet, or <c>null</c> when there is no such collection for the profile.</returns>
    public async Task<BaseItemDto?> GetAsync(Guid id, Guid profileId, CancellationToken cancellationToken)
    {
        var collection = await collections.GetAsync(id, profileId, false, cancellationToken).ConfigureAwait(false);
        return collection is null ? null : Mapper().MapCollection(collection, await ImagesAsync([id], cancellationToken).ConfigureAwait(false), ViewId, detail: true);
    }

    /// <summary>Answers the collections of a visible item as a page of Jellyfin BoxSets.</summary>
    /// <param name="itemId">The requested item.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="query">The paging parameters.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The BoxSets, or a 404 for a missing or hidden item.</returns>
    public async Task<IResult> ListContainingItemAsync(Guid itemId, Guid profileId, IQueryCollection query, CancellationToken cancellationToken)
    {
        var visible = await collections.ListContainingItemAsync(itemId, profileId, cancellationToken).ConfigureAwait(false);
        if (visible is null)
        {
            return Results.NotFound();
        }

        var startIndex = Math.Max(0, BrowseRequest.Int(query, "StartIndex") ?? 0);
        var limit = BrowseRequest.Limit(query, null) ?? BrowseRequest.MaxLimit;
        var page = visible.Skip(startIndex).Take(limit).ToArray();
        var images = await ImagesAsync([.. page.Select(collection => collection.Id)], cancellationToken).ConfigureAwait(false);
        var mapper = Mapper();
        var items = page.Select(collection => mapper.MapCollection(collection, images, ViewId)).ToArray();
        return Results.Json(new QueryResult<BaseItemDto>(items, visible.Count, startIndex), CompatJson.Options);
    }

    /// <summary>Answers <c>/Items</c> when the request is about collections: the BoxSets, the titles of one, or a collapsed library list.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The answer, or <c>null</c> when the request is an ordinary item list.</returns>
    public async Task<IResult?> TryListAsync(IQueryCollection query, Guid profileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var startIndex = BrowseRequest.Int(query, "StartIndex") is > 0 and var start ? start : 0;
        var limit = BrowseRequest.Limit(query, null) ?? BrowseRequest.MaxLimit;
        var parent = BrowseRequest.Guid(query, "ParentId");
        var include = BrowseRequest.List(query, "IncludeItemTypes");

        if (include.Contains("BoxSet", StringComparer.OrdinalIgnoreCase) || parent == ViewId)
        {
            if (IsMixedBoxSetRequest(query))
            {
                // BoxSets and titles together (a search of every type, GAPS #153): the endpoint merges both lists.
                return null;
            }

            if (SearchTerm(query) is { } term)
            {
                var matching = await SearchBoxSetsAsync(profileId, term, cancellationToken).ConfigureAwait(false);
                return Results.Json(new QueryResult<BaseItemDto>([.. matching.Skip(startIndex).Take(limit)], matching.Count, startIndex), CompatJson.Options);
            }

            return await ListBoxSetsAsync(profileId, startIndex, limit, cancellationToken).ConfigureAwait(false);
        }

        if (parent is not { } parentId)
        {
            return null;
        }

        if (await collections.GetAsync(parentId, profileId, false, cancellationToken).ConfigureAwait(false) is not null)
        {
            return await ListMembersAsync(query, parentId, profileId, startIndex, limit, cancellationToken).ConfigureAwait(false);
        }

        return await TryCollapseAsync(query, parentId, profileId, startIndex, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells whether a request asks for BoxSets and titles together (<c>IncludeItemTypes=Movie,Series,BoxSet,…</c>), as the
    /// Smart-TV fork's search does in one request; such a list holds the matching collections followed by the matching titles.
    /// </summary>
    /// <param name="query">The query string.</param>
    /// <returns><c>true</c> when <c>IncludeItemTypes</c> names <c>BoxSet</c> and at least one title kind, outside the "Collections" view.</returns>
    public bool IsMixedBoxSetRequest(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return BrowseRequest.List(query, "IncludeItemTypes").Contains("BoxSet", StringComparer.OrdinalIgnoreCase)
            && BrowseRequest.Guid(query, "ParentId") != ViewId
            && BrowseRequest.Kinds(query, []) is not null;
    }

    /// <summary>
    /// Lists the collections the profile sees whose name holds <paramref name="term"/> (any case), by sort name; every
    /// collection when there is no term. The list goes through the visibility filter of <see cref="ICollectionQueries"/>.
    /// </summary>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="term">The search term, or <c>null</c> for every collection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The mapped BoxSets.</returns>
    public async Task<IReadOnlyList<BaseItemDto>> SearchBoxSetsAsync(Guid profileId, string? term, CancellationToken cancellationToken)
    {
        var wanted = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
        List<CollectionDto> found = [];
        for (var page = 1; ; page++)
        {
            var result = await collections.ListAsync(profileId, false, new PageRequest(page, PageSize), cancellationToken).ConfigureAwait(false);
            found.AddRange(wanted is null ? result.Items : result.Items.Where(collection => CultureInfo.InvariantCulture.CompareInfo.IndexOf(collection.Name, wanted, CompareOptions.IgnoreCase) >= 0));
            if (result.Items.Count < PageSize || page * PageSize >= result.TotalItems)
            {
                break;
            }
        }

        var images = await ImagesAsync([.. found.Select(collection => collection.Id)], cancellationToken).ConfigureAwait(false);
        var mapper = Mapper();
        return [.. found.Select(collection => mapper.MapCollection(collection, images, ViewId))];
    }

    private static string? SearchTerm(IQueryCollection query) =>
        query["SearchTerm"].ToString() is var term && !string.IsNullOrWhiteSpace(term) ? term.Trim() : null;

    private async Task<IResult> ListBoxSetsAsync(Guid profileId, int startIndex, int limit, CancellationToken cancellationToken)
    {
        var (found, total) = await PageAsync(
            startIndex,
            limit,
            async (page, token) =>
            {
                var result = await collections.ListAsync(profileId, false, new PageRequest(page, PageSize), token).ConfigureAwait(false);
                return (result.Items, result.TotalItems);
            },
            cancellationToken).ConfigureAwait(false);
        var images = await ImagesAsync([.. found.Select(collection => collection.Id)], cancellationToken).ConfigureAwait(false);
        var mapper = Mapper();
        return Results.Json(new QueryResult<BaseItemDto>([.. found.Select(collection => mapper.MapCollection(collection, images, ViewId))], total, startIndex), CompatJson.Options);
    }

    private async Task<IResult> ListMembersAsync(IQueryCollection query, Guid collectionId, Guid profileId, int startIndex, int limit, CancellationToken cancellationToken)
    {
        var ids = await collections.ListItemIdsAsync(collectionId, profileId, cancellationToken).ConfigureAwait(false);
        var slice = ids.Skip(startIndex).Take(limit).ToArray();
        var items = await LoadAsync(slice, profileId, cancellationToken).ConfigureAwait(false);
        var ordered = slice.Where(items.ContainsKey).Select(id => items[id]).ToArray();
        await CompatTrickplayInfo.AddRequestedInfoAsync(ordered, query, trickplay, cancellationToken).ConfigureAwait(false);
        return Results.Json(new QueryResult<BaseItemDto>(ordered, ids.Count, startIndex), CompatJson.Options);
    }

    private async Task<IResult?> TryCollapseAsync(IQueryCollection query, Guid libraryId, Guid profileId, int startIndex, int limit, CancellationToken cancellationToken)
    {
        if (!await ShouldCollapseAsync(query, libraryId, profileId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var (entries, total) = await PageAsync(
            startIndex,
            limit,
            async (page, token) =>
            {
                var result = await libraryItems.ListByLibraryAsync(libraryId, profileId, new PageRequest(page, PageSize), token).ConfigureAwait(false);
                return (result.Items, result.TotalItems);
            },
            cancellationToken).ConfigureAwait(false);
        var itemIds = entries.Where(entry => entry.Kind != ItemKind.Collection).Select(entry => entry.Id).ToArray();
        var items = await LoadAsync(itemIds, profileId, cancellationToken).ConfigureAwait(false);
        var collectionIds = entries.Where(entry => entry.Kind == ItemKind.Collection).Select(entry => entry.Id).ToArray();
        var images = await ImagesAsync(collectionIds, cancellationToken).ConfigureAwait(false);
        var mapper = Mapper();
        List<BaseItemDto> mapped = [];
        foreach (var entry in entries)
        {
            if (entry.Kind == ItemKind.Collection)
            {
                if (await collections.GetAsync(entry.Id, profileId, false, cancellationToken).ConfigureAwait(false) is { } collection)
                {
                    mapped.Add(mapper.MapCollection(collection, images, ViewId));
                }
            }
            else if (items.TryGetValue(entry.Id, out var item))
            {
                mapped.Add(item);
            }
        }

        await CompatTrickplayInfo.AddRequestedInfoAsync(mapped, query, trickplay, cancellationToken).ConfigureAwait(false);
        return Results.Json(new QueryResult<BaseItemDto>(mapped, total, startIndex), CompatJson.Options);
    }

    // The library's switch is on, the app did not opt out, and the request is a plain list by name.
    private async Task<bool> ShouldCollapseAsync(IQueryCollection query, Guid libraryId, Guid profileId, CancellationToken cancellationToken)
    {
        if (query.ContainsKey("CollapseBoxSetItems") && !BrowseRequest.Flag(query, "CollapseBoxSetItems"))
        {
            return false;
        }

        var sort = BrowseRequest.Sort(query);
        var byName = sort.Count == 0 || (sort.Any(key => key.Field == BrowseSortField.Title) && sort.All(key => key.Field is BrowseSortField.Title or BrowseSortField.IndexNumber or BrowseSortField.ParentIndexNumber) && sort.All(key => !key.Descending));
        var kinds = BrowseRequest.Kinds(query, BrowseRequest.VideoKinds);
        if (!byName
            || kinds is null
            || !kinds.Contains(ItemKind.Movie)
            || query["SearchTerm"].ToString().Length > 0
            || BrowseRequest.List(query, "Ids").Count > 0
            || BrowseRequest.List(query, "Filters").Count > 0
            || BrowseRequest.Flag(query, "IsFavorite")
            || await settings.GetSettingsAsync(libraryId, cancellationToken).ConfigureAwait(false) is not { Collapse: true })
        {
            return false;
        }

        // A mixed library lists films and series together; a request for films alone cannot be collapsed without dropping the series from the pages.
        return kinds.Contains(ItemKind.Series)
            || (await browse.ListViewsAsync(profileId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(view => view.Id == libraryId) is { HasSeries: false };
    }

    private async Task<Dictionary<Guid, BaseItemDto>> LoadAsync(Guid[] ids, Guid profileId, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return [];
        }

        var page = await browse.QueryAsync(new BrowseQuery { ProfileId = profileId, Recursive = true, Ids = ids, Kinds = BrowseRequest.VideoKinds }, cancellationToken).ConfigureAwait(false);
        var mapper = Mapper();
        return page.Items.ToDictionary(item => item.Id, item => mapper.Map(item));
    }

    private async Task<ItemImages> ImagesAsync(IReadOnlyList<Guid> collectionIds, CancellationToken cancellationToken)
    {
        List<Core.Items.Images.ItemImage> all = [];
        foreach (var id in collectionIds)
        {
            all.AddRange(await settings.ListImagesAsync(id, cancellationToken).ConfigureAwait(false));
        }

        return new ItemImages(all);
    }

    // The entries from startIndex, limit of them, from pages of PageSize; the total is the list's own.
    private static async Task<(IReadOnlyList<T> Items, int Total)> PageAsync<T>(
        int startIndex,
        int limit,
        Func<int, CancellationToken, Task<(IReadOnlyList<T> Items, int Total)>> read,
        CancellationToken cancellationToken)
    {
        if (limit == 0)
        {
            return ([], (await read(1, cancellationToken).ConfigureAwait(false)).Total);
        }

        var found = new List<T>();
        var total = 0;
        var first = (startIndex / PageSize) + 1;
        var last = ((startIndex + limit - 1) / PageSize) + 1;
        for (var page = first; page <= last; page++)
        {
            var (items, count) = await read(page, cancellationToken).ConfigureAwait(false);
            total = count;
            found.AddRange(items);
            if (items.Count < PageSize)
            {
                break;
            }
        }

        return ([.. found.Skip(startIndex - ((first - 1) * PageSize)).Take(limit)], total);
    }

    private BaseItemMapper Mapper() => new(server.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture));
}
