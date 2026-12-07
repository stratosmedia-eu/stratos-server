// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Watchlist.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk;
using Stratos.Sdk.Home;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the rows of the home screen: <c>/api/v1/accounts/me/continue</c>, <c>/next-up</c>, <c>/history</c> (OREQ-06) and <c>/home</c> (PROG-02).</summary>
internal static class HomeEndpoints
{
    private const int DefaultLimit = 20;
    private const string ContinuePath = "/api/v1/accounts/me/continue";
    private const string NextUpPath = "/api/v1/accounts/me/next-up";

    /// <summary>Maps the home endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapHomeEndpoints(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/accounts/me").WithTags("Home").RequireAuthorization(AuthPolicies.Viewer);
        me.MapGet("/continue", ContinueAsync)
            .WithSummary("List what the profile is watching")
            .WithDescription("Movies and episodes the profile started and did not finish, the one played last first. Query: limit (1 to 100, default 20). Only libraries the profile may see.")
            .Produces<IReadOnlyList<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        me.MapGet("/next-up", NextUpAsync)
            .WithSummary("List the episodes to watch next")
            .WithDescription("For each series the profile is watching, the first unplayed episode after the last one it played, newest activity first. Specials are skipped; a next episode that is already started is in `continue`. Query: limit (1 to 100, default 20); seriesId (optional): answer only the episode to play next in that series, the first one when the profile has not started it (a started episode is answered with its `userData`, for \"Resume\"), an empty list when all is played; a series the profile may not see, or an id that is not a series, is a 404, and `limit` is ignored.")
            .Produces<IReadOnlyList<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        me.MapGet("/history", HistoryAsync)
            .WithSummary("List the profile's watch history")
            .WithDescription("Movies and episodes the profile has played to the end, the one played last first (OREQ-06). Only the asking profile's own history, only libraries it may see; items in progress are in `continue`. Query: page, pageSize (up to 100, default 20). `userData.lastPlayedAt` is when it was last played.")
            .Produces<PagedResult<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        me.MapGet("/home", HomeAsync)
            .WithSummary("List the rows of the home screen")
            .WithDescription("The rows in the order every client shows them: continue watching, next up, then recently added per library. A row is listed only when it has items for this profile. Each row says the path that lists its items.")
            .Produces<IReadOnlyList<HomeRowDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return api;
    }

    private static async Task<IResult> ContinueAsync(ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, IItemTextStore texts, WatchlistHandler watchlist, CancellationToken cancellationToken, int limit = DefaultLimit)
    {
        if (!TryReadRequest(user, limit, out var profileId, out var problem))
        {
            return problem!;
        }

        var items = await ContinueItemsAsync(queries, profileId, limit, cancellationToken);
        return Results.Ok(await SummariesAsync(items, user, watchlist, images, texts, cancellationToken));
    }

    private static async Task<IResult> NextUpAsync(ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, IItemTextStore texts, WatchlistHandler watchlist, CancellationToken cancellationToken, int limit = DefaultLimit, Guid? seriesId = null)
    {
        if (!TryReadRequest(user, limit, out var profileId, out var problem))
        {
            return problem!;
        }

        if (seriesId is { } series)
        {
            var found = await queries.GetAsync(series, profileId, cancellationToken);
            if (found is null || found.Kind != ItemKind.Series)
            {
                return ProblemResult.From(MediaItemErrors.NotFound(series));
            }

            var episode = await queries.GetNextUpForSeriesAsync(profileId, series, cancellationToken);
            return Results.Ok(await SummariesAsync(episode is null ? [] : [episode], user, watchlist, images, texts, cancellationToken));
        }

        var items = await queries.ListNextUpAsync(profileId, limit, cancellationToken);
        return Results.Ok(await SummariesAsync(items, user, watchlist, images, texts, cancellationToken));
    }

    private static async Task<IResult> HistoryAsync(ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, WatchlistHandler watchlist, CancellationToken cancellationToken, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."] });
        }

        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var result = await queries.QueryAsync(
            new BrowseQuery
            {
                ProfileId = profileId,
                Recursive = true,
                Kinds = ItemEndpoints.LatestKinds,
                Played = true,
                Sort = [new BrowseSort(BrowseSortField.LastPlayed, Descending: true)],
                StartIndex = (int)request.Offset,
                Limit = request.PageSize,
            },
            cancellationToken);
        return Results.Ok(PagedResult.Create(await SummariesAsync(result.Items, user, watchlist, images, null, cancellationToken), request, result.TotalCount));
    }

    private static async Task<IResult> HomeAsync(ClaimsPrincipal user, IItemBrowseQueries queries, ILibraryQueries libraries, CancellationToken cancellationToken)
    {
        if (!TryReadRequest(user, DefaultLimit, out var profileId, out var problem))
        {
            return problem!;
        }

        var rows = new List<HomeRowDto>();
        if ((await ContinueItemsAsync(queries, profileId, 1, cancellationToken)).Count > 0)
        {
            rows.Add(new HomeRowDto(HomeRowKind.ContinueWatching, ContinuePath));
        }

        if ((await queries.ListNextUpAsync(profileId, 1, cancellationToken)).Count > 0)
        {
            rows.Add(new HomeRowDto(HomeRowKind.NextUp, NextUpPath));
        }

        foreach (var library in await libraries.ListVisibleAsync(profileId, cancellationToken))
        {
            var latest = await queries.QueryAsync(
                new BrowseQuery { ProfileId = profileId, ParentId = library.Id, Recursive = true, Kinds = ItemEndpoints.LatestKinds, Limit = 1 },
                cancellationToken);
            if (latest.TotalCount > 0)
            {
                rows.Add(new HomeRowDto(HomeRowKind.RecentlyAdded, $"{ApiEndpoints.V1Prefix}/items/latest?libraryId={library.Id}", library.Id, library.Name));
            }
        }

        return Results.Ok(rows);
    }

    /// <summary>Maps a row of items to summaries, with <c>userData.inWatchlist</c> for the asking profile's list (CAPI-17).</summary>
    private static async Task<IReadOnlyList<MediaItemSummaryDto>> SummariesAsync(IReadOnlyList<BrowseItem> items, ClaimsPrincipal user, WatchlistHandler watchlist, IItemImageStore images, IItemTextStore? texts, CancellationToken cancellationToken) =>
        await ItemEndpoints.ToSummariesAsync(items, images, cancellationToken, await ItemEndpoints.WatchedAsync(watchlist, user, [.. items.Select(item => item.Id)], cancellationToken), texts);

    private static async Task<IReadOnlyList<BrowseItem>> ContinueItemsAsync(IItemBrowseQueries queries, Guid profileId, int limit, CancellationToken cancellationToken) =>
        (await queries.QueryAsync(
            new BrowseQuery
            {
                ProfileId = profileId,
                Recursive = true,
                Kinds = ItemEndpoints.LatestKinds,
                Resumable = true,
                Sort = [new BrowseSort(BrowseSortField.LastPlayed, Descending: true)],
                Limit = limit,
            },
            cancellationToken)).Items;

    private static bool TryReadRequest(ClaimsPrincipal user, int limit, out Guid profileId, out IResult? problem)
    {
        problem = null;
        profileId = Guid.Empty;
        if (limit is < 1 or > PageRequest.MaxPageSize)
        {
            problem = ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = [$"limit is 1 to {PageRequest.MaxPageSize}."] });
            return false;
        }

        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId))
        {
            problem = ProblemResult.From(AuthErrors.InvalidToken);
            return false;
        }

        return true;
    }
}
