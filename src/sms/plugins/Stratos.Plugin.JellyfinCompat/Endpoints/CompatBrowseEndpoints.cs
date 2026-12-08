// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Music;
using Stratos.Core.People;
using Stratos.Core.Server;
using Stratos.Core.Trickplay;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk;
using System.Globalization;
using System.Security.Claims;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The browse routes (JFC-03a): library views, item lists, one item, seasons, episodes, and the latest items.
/// What the clients send and read was recorded in study JFC-R4. Every answer comes from
/// <see cref="IItemBrowseQueries"/>, which applies the visibility filter (D-13): an item of a library the profile
/// may not see is answered like a missing one.
/// </summary>
internal static partial class CompatBrowseEndpoints
{
    private const int LatestDefaultLimit = 20;

    public static void Map(RouteGroupBuilder compat)
    {
        var browse = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);

        browse.MapGet("/UserViews", GetViewsAsync);
        browse.MapGet("/Items", GetItemsAsync);
        browse.MapGet("/Items/Latest", GetLatestAsync);
        browse.MapGet("/Items/Filters", GetFiltersLegacyAsync);
        browse.MapGet("/Items/Filters2", GetFilters2Async);
        browse.MapGet("/Genres", GetGenresAsync);
        browse.MapGet("/Studios", GetStudiosAsync);
        browse.MapGet("/Persons", GetPersonsAsync);
        browse.MapGet("/Items/{itemId:guid}", GetItemAsync);
        browse.MapGet("/Items/{itemId:guid}/Collections", GetItemCollectionsAsync);
        browse.MapGet("/Shows/{seriesId:guid}/Seasons", GetSeasonsAsync);
        browse.MapGet("/Shows/{seriesId:guid}/Episodes", GetEpisodesAsync);

        // The same answers under the user's own id; any other user's id is "not found", as for /Users/{id}.
        browse.MapGet("/Users/{userId:guid}/Items", (Guid userId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, CollectionBrowser collections, [FromServices] IItemFacetQueries facets, [FromServices] ITrickplayReader trickplay, [FromServices] IMusicCatalogQueries? music, ILoggerFactory loggers, CancellationToken ct) =>
            IsOwn(userId, user) ? GetItemsAsync(request, user, queries, images, texts, server, collections, facets, trickplay, music, loggers, ct) : Task.FromResult(Results.NotFound()));
        browse.MapGet("/Users/{userId:guid}/Items/Latest", (Guid userId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken ct) =>
            IsOwn(userId, user) ? GetLatestAsync(request, user, queries, images, texts, server, trickplay, ct) : Task.FromResult(Results.NotFound()));
        browse.MapGet("/Users/{userId:guid}/Items/{itemId:guid}", (Guid userId, Guid itemId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, CollectionBrowser collections, [FromServices] ITrickplayReader trickplay, [FromServices] IItemPeopleStore credits, [FromServices] IPersonStore people, CancellationToken ct) =>
            IsOwn(userId, user) ? GetItemAsync(itemId, request, user, queries, images, texts, server, collections, trickplay, credits, people, ct) : Task.FromResult(Results.NotFound()));
    }

    private static async Task<IResult> GetPersonsAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IPersonStore people,
        IServerDescription server, CancellationToken cancellationToken)
    {
        if (BrowseRequest.Guid(request.Query, "UserId") is { } requested && requested != Guid.Empty && !IsOwn(requested, user))
        {
            return Results.NotFound();
        }

        var startIndex = Math.Max(0, BrowseRequest.Int(request.Query, "StartIndex") ?? 0);
        var limit = BrowseRequest.Limit(request.Query, null) ?? BrowseRequest.MaxLimit;
        var name = request.Query["SearchTerm"].ToString();
        if (name.Contains('\0', StringComparison.Ordinal))
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        var (matches, total) = await people.SearchAsync(Profile(user), name, startIndex, limit,
            includeTotal: BrowseRequest.IncludeTotalRecordCount(request.Query), cancellationToken: cancellationToken);
        var mapper = Mapper(server);
        return Results.Json(new QueryResult<BaseItemDto>([.. matches.Select(mapper.MapPerson)], total, startIndex), CompatJson.Options);
    }

    private static async Task<IResult> GetViewsAsync(ClaimsPrincipal user, IItemBrowseQueries queries, IServerDescription server, CollectionBrowser collections, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var views = await queries.ListViewsAsync(profile, cancellationToken);
        var mapper = Mapper(server);

        // Collections are a view of their own once there is one to show (COLL-04).
        var items = views.Select(mapper.MapView).ToList();
        if (await collections.HasCollectionsAsync(profile, cancellationToken))
        {
            items.Add(mapper.MapCollectionsView(collections.ViewId));
        }

        return Results.Json(new QueryResult<BaseItemDto>(items, items.Count, 0), CompatJson.Options);
    }

    private static async Task<IResult> GetItemsAsync(HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images,
        [FromServices] IItemTextStore texts, IServerDescription server, CollectionBrowser collections, [FromServices] IItemFacetQueries facets,
        [FromServices] ITrickplayReader trickplay, [FromServices] IMusicCatalogQueries? music, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        CompatItemFilterLog.Write(request.Query, loggers.CreateLogger("Stratos.Plugin.JellyfinCompat.Items"));
        var profileId = Profile(user);
        var startIndex = BrowseRequest.Int(request.Query, "StartIndex") is > 0 and var start ? start : 0;
        var filters = await ResolveTitleFiltersAsync(request.Query, profileId, facets, music, cancellationToken);
        if (filters is null)
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        if (await collections.TryListAsync(request.Query, filters, cancellationToken) is { } handled)
        {
            return handled;
        }

        if (BrowseRequest.Items(request.Query, profileId, filters.NameFilter) is not { } query)
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        var ids = filters.Ids.Count == 0 ? query.Ids : query.Ids.Count == 0 ? filters.Ids : [.. query.Ids.Intersect(filters.Ids)];
        if (filters.Ids.Count > 0 && ids.Count == 0)
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        query = query with
        {
            Ids = ids,
            Studios = filters.Studios,
            PersonIds = filters.PersonIds,
            Genres = filters.Genres,
            OfficialRatings = filters.OfficialRatings,
            ProviderIds = filters.ProviderIds,
        };

        if (!CollectionBrowser.HasTitleFilter(filters) && collections.IsMixedBoxSetRequest(request.Query))
        {
            // One list of the matching collections, then the matching titles (GAPS #153); the page runs across both.
            IReadOnlyList<BaseItemDto> boxSets = query.InWatchlist == true
                ? []
                : await collections.SearchBoxSetsAsync(profileId, query.SearchTerm, filters.NameFilter, cancellationToken);
            var limit = BrowseRequest.Limit(request.Query, null) ?? BrowseRequest.MaxLimit;
            BaseItemDto[] fromBoxSets = [.. boxSets.Skip(startIndex).Take(limit)];
            var (titles, titleCount) = await MapPageAsync(
                query with { StartIndex = Math.Max(0, startIndex - boxSets.Count), Limit = limit - fromBoxSets.Length },
                request.Query,
                queries,
                images,
                texts,
                server,
                trickplay,
                cancellationToken);
            var total = BrowseRequest.IncludeTotalRecordCount(request.Query) ? boxSets.Count + titleCount : 0;
            return Results.Json(new QueryResult<BaseItemDto>([.. fromBoxSets, .. titles], total, startIndex), CompatJson.Options);
        }

        return await ListAsync(query, request.Query, queries, images, texts, server, trickplay, cancellationToken);
    }

    // The genres below a parent (a library), as the "Genres" page of the apps lists them (CAPI-12): items of type "Genre", by name.
    private static async Task<IResult> GetGenresAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IItemFacetQueries facets, IServerDescription server, CancellationToken cancellationToken)
    {
        var parent = BrowseRequest.Guid(request.Query, "ParentId");
        var kinds = BrowseRequest.Kinds(request.Query, [ItemKind.Movie, ItemKind.Series]);
        var startIndex = BrowseRequest.Int(request.Query, "StartIndex") is > 0 and var start ? start : 0;
        if ((request.Query.ContainsKey("ParentId") && parent is null) || kinds is null)
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        var term = request.Query["SearchTerm"].ToString();
        var genres = (await facets.ListFiltersAsync(Profile(user), parent, kinds, cancellationToken)).Genres
            .Where(genre => term.Length == 0 || genre.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();
        var descending = BrowseRequest.List(request.Query, "SortOrder").Any(order => order.Equals("Descending", StringComparison.OrdinalIgnoreCase));
        var ordered = descending ? genres.Reverse() : genres;
        var page = ordered.Skip(startIndex).Take(BrowseRequest.Limit(request.Query, null) ?? BrowseRequest.MaxLimit)
            .Select(genre => new BaseItemDto(CompatGenres.IdOf(genre.Name), genre.Name, server.Id.ToString("N", CultureInfo.InvariantCulture), "Genre") { SortName = genre.Name, IsFolder = true, ChildCount = genre.ItemCount })
            .ToArray();
        return Results.Json(new QueryResult<BaseItemDto>(page, genres.Length, startIndex), CompatJson.Options);
    }

    private static async Task<IResult> GetFiltersLegacyAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IItemFacetQueries facets, CancellationToken cancellationToken)
    {
        var filters = await FiltersAsync(request, user, facets, cancellationToken);
        return Results.Json(new QueryFiltersLegacyDto([.. filters.Genres.Select(genre => genre.Name)], [], filters.OfficialRatings, filters.Years), CompatJson.Options);
    }

    private static async Task<IResult> GetFilters2Async(HttpRequest request, ClaimsPrincipal user, [FromServices] IItemFacetQueries facets, CancellationToken cancellationToken)
    {
        var filters = await FiltersAsync(request, user, facets, cancellationToken);
        return Results.Json(new QueryFiltersDto([.. filters.Genres.Select(genre => new NameGuidPairDto(genre.Name, CompatGenres.IdOf(genre.Name)))], []), CompatJson.Options);
    }

    private static async Task<ItemFilterFacets> FiltersAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IItemFacetQueries facets, CancellationToken cancellationToken)
    {
        var parent = BrowseRequest.Guid(request.Query, "ParentId");
        var kinds = BrowseRequest.Kinds(request.Query, [ItemKind.Movie, ItemKind.Series]);
        if ((request.Query.ContainsKey("ParentId") && parent is null) || kinds is null)
        {
            return new ItemFilterFacets([], [], []);
        }

        return await facets.ListFiltersAsync(Profile(user), parent, kinds, cancellationToken);
    }

    private static async Task<IResult> GetLatestAsync(HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        // Not a QueryResult: Jellyfin answers this route with a bare array and every client reads it that way.
        var grouped = !request.Query.ContainsKey("GroupItems") || BrowseRequest.Flag(request.Query, "GroupItems");
        var kinds = BrowseRequest.Kinds(request.Query, grouped ? [ItemKind.Movie, ItemKind.Series] : [ItemKind.Movie, ItemKind.Episode]);
        var parent = BrowseRequest.Guid(request.Query, "ParentId");
        if (kinds is null || (request.Query.ContainsKey("ParentId") && parent is null))
        {
            return Results.Json(Array.Empty<BaseItemDto>(), CompatJson.Options);
        }

        var query = new BrowseQuery
        {
            ProfileId = Profile(user),
            ParentId = parent,
            Recursive = true,
            Kinds = kinds,
            Sort = [new(BrowseSortField.DateAdded, Descending: true)],
            Limit = BrowseRequest.Limit(request.Query, LatestDefaultLimit),
            IncludeTotalCount = false,
        };
        var (items, _) = await MapPageAsync(query, request.Query, queries, images, texts, server, trickplay, cancellationToken);
        return Results.Json(items, CompatJson.Options);
    }

    private static async Task<IResult> GetItemAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, CollectionBrowser collections, [FromServices] ITrickplayReader trickplay, [FromServices] IItemPeopleStore credits, [FromServices] IPersonStore people, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var mapper = Mapper(server);
        if (await queries.GetAsync(itemId, profile, cancellationToken) is { } item)
        {
            var detail = mapper.Map(item, detail: true, images: await ItemImages.LoadAsync(images, [item], cancellationToken), texts: await TextsAsync(texts, null, [item], always: true, cancellationToken));
            return Results.Json(detail with
            {
                Trickplay = await CompatTrickplayInfo.ForItemAsync(itemId, trickplay,
                    includeEmpty: detail.MediaType == "Video" && CompatTrickplayInfo.WantsField(request.Query),
                    cancellationToken),
                People = BaseItemMapper.MapPeople(await credits.ListAsync(itemId, cancellationToken)),
            }, CompatJson.Options);
        }

        if (await collections.GetAsync(itemId, profile, cancellationToken) is { } boxSet)
        {
            return Results.Json(boxSet, CompatJson.Options);
        }

        if (itemId == collections.ViewId && await collections.HasCollectionsAsync(profile, cancellationToken))
        {
            return Results.Json(mapper.MapCollectionsView(itemId), CompatJson.Options);
        }

        // A library view has the id of its library, and the apps ask for it like for any item.
        var view = (await queries.ListViewsAsync(profile, cancellationToken)).FirstOrDefault(candidate => candidate.Id == itemId);
        if (view is not null)
        {
            return Results.Json(mapper.MapView(view), CompatJson.Options);
        }

        var (matches, _) = await people.SearchAsync(profile, null, 0, 1, personId: itemId, includeTotal: false,
            cancellationToken: cancellationToken);
        return matches.Count == 0 ? Results.NotFound() : Results.Json(mapper.MapPerson(matches[0]), CompatJson.Options);
    }

    private static async Task<IResult> GetSeasonsAsync(Guid seriesId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        if (!await IsSeriesAsync(seriesId, profile, queries, cancellationToken))
        {
            return Results.NotFound();
        }

        var query = new BrowseQuery
        {
            ProfileId = profile,
            ParentId = seriesId,
            Kinds = [ItemKind.Season],
            Sort = [new(BrowseSortField.IndexNumber), new(BrowseSortField.Title)],
        };
        return await ListAsync(query, request.Query, queries, images, texts, server, trickplay, cancellationToken);
    }

    private static async Task<IResult> GetEpisodesAsync(Guid seriesId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        if (!await IsSeriesAsync(seriesId, profile, queries, cancellationToken))
        {
            return Results.NotFound();
        }

        // A season id narrows to that season's children; a season number to the episodes of the season with that number.
        var seasonId = BrowseRequest.Guid(request.Query, "SeasonId");
        var query = new BrowseQuery
        {
            ProfileId = profile,
            ParentId = seasonId ?? seriesId,
            Recursive = seasonId is null,
            Kinds = [ItemKind.Episode],
            ParentIndexNumber = seasonId is null ? BrowseRequest.Int(request.Query, "Season") : null,
            Sort = [new(BrowseSortField.ParentIndexNumber), new(BrowseSortField.IndexNumber), new(BrowseSortField.Title)],
        };
        return await ListAsync(query, request.Query, queries, images, texts, server, trickplay, cancellationToken);
    }

    // Applies the paging and the field list the client sent to a query the route built, and answers with a QueryResult.
    internal static async Task<IResult> ListAsync(BrowseQuery query, IQueryCollection parameters, IItemBrowseQueries queries, IItemImageStore images, [FromServices] IItemTextStore texts, IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var paged = query with
        {
            StartIndex = BrowseRequest.Int(parameters, "StartIndex") is > 0 and var start ? start : 0,
            Limit = query.Limit ?? BrowseRequest.Limit(parameters, null),
        };
        var (items, total) = await MapPageAsync(paged, parameters, queries, images, texts, server, trickplay, cancellationToken);
        return Results.Json(new QueryResult<BaseItemDto>(items, total, paged.StartIndex), CompatJson.Options);
    }

    // One page of titles, mapped with their pictures and (when asked for) texts, and the total of the whole list.
    private static async Task<(BaseItemDto[] Items, int Total)> MapPageAsync(BrowseQuery paged, IQueryCollection parameters, IItemBrowseQueries queries, IItemImageStore images, IItemTextStore texts, IServerDescription server, ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var page = await queries.QueryAsync(
            paged with
            {
                IncludeTotalCount = paged.IncludeTotalCount && BrowseRequest.IncludeTotalRecordCount(parameters),
                IncludeFolderTags = false,
            }, cancellationToken);
        var mapper = Mapper(server);
        var withSources = WantsSources(parameters);
        var pictures = await ItemImages.LoadAsync(images, page.Items, cancellationToken);
        var stored = await TextsAsync(texts, parameters, page.Items, always: false, cancellationToken);
        var originalTitle = BrowseRequest.WantsOriginalTitle(parameters);
        var items = page.Items.Select(item => mapper.Map(item, withSources: withSources, images: pictures, texts: stored, withOriginalTitle: originalTitle)).ToArray();
        await CompatTrickplayInfo.AddRequestedInfoAsync(items, parameters, trickplay, cancellationToken);
        return (items, page.TotalCount);
    }

    private static async Task<bool> IsSeriesAsync(Guid id, Guid profile, IItemBrowseQueries queries, CancellationToken cancellationToken) =>
        await queries.GetAsync(id, profile, cancellationToken) is { } item && item.Kind == ItemKind.Series;

    // The texts of a page (CAPI-11): one batch read, never one per item. A list reads them only when the client names a field that
    // needs them in Fields (Jellyfin's rule); an item's own page always does.
    internal static async Task<IReadOnlyDictionary<Guid, ItemTexts>?> TextsAsync([FromServices] IItemTextStore texts, IQueryCollection? parameters, IReadOnlyList<BrowseItem> items, bool always, CancellationToken cancellationToken)
    {
        if (items.Count == 0 || (!always && !WantsTexts(parameters!)))
        {
            return null;
        }

        return await texts.ListAsync([.. items.Select(item => item.Id)], cancellationToken);
    }

    internal static bool WantsTexts(IQueryCollection query) =>
        BrowseRequest.List(query, "Fields").Any(field => TextFields.Contains(field));

    private static readonly HashSet<string> TextFields = new(["Overview", "Taglines", "Genres", "CommunityRating", "OriginalTitle"], StringComparer.OrdinalIgnoreCase);

    internal static bool WantsSources(IQueryCollection query) =>
        BrowseRequest.List(query, "Fields").Contains("MediaSources", StringComparer.OrdinalIgnoreCase);

    private static bool IsOwn(Guid userId, ClaimsPrincipal user) => userId == Profile(user);

    private static Guid Profile(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture);

    internal static BaseItemMapper Mapper(IServerDescription server) => new(server.Id.ToString("N", CultureInfo.InvariantCulture));
}
