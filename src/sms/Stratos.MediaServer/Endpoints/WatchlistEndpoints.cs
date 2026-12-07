// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Watchlist.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>"My list" (PROG-06): the items the profile has put on its own list.</summary>
internal static class WatchlistEndpoints
{
    /// <summary>Maps the watchlist endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapWatchlistEndpoints(this RouteGroupBuilder api)
    {
        var list = api.MapGroup("/accounts/me/watchlist").WithTags("Watchlist").RequireAuthorization(AuthPolicies.Viewer);

        list.MapGet("/", ListAsync)
            .WithSummary("List my list")
            .WithDescription("The items on the profile's list, newest first, through the libraries the profile may see. Query: page (default 1), pageSize (1 to 100, default 20).")
            .Produces<PagedResult<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        list.MapPut("/{itemId:guid}", AddAsync)
            .WithSummary("Add an item to my list")
            .WithDescription("Puts a movie, series, season or episode on the profile's list. Answers 204; an item the profile may not see is a 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        list.MapDelete("/{itemId:guid}", RemoveAsync)
            .WithSummary("Remove an item from my list")
            .WithDescription("Takes the item off the profile's list. Answers 204 also when it was not on the list.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> AddAsync(Guid itemId, ClaimsPrincipal user, WatchlistHandler watchlist, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await watchlist.AddAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> RemoveAsync(Guid itemId, ClaimsPrincipal user, WatchlistHandler watchlist, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await watchlist.RemoveAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, WatchlistHandler watchlist, IItemBrowseQueries queries, IItemImageStore images, CancellationToken cancellationToken, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["pageSize"] = [$"pageSize is 1 to {PageRequest.MaxPageSize}, page is 1 or more."] });
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var (ids, total) = await watchlist.ListAsync(profileId, (int)request.Offset, request.PageSize, cancellationToken).ConfigureAwait(false);
        var items = new List<BrowseItem>(ids.Count);
        foreach (var id in ids)
        {
            if (await queries.GetAsync(id, profileId, cancellationToken).ConfigureAwait(false) is { } item)
            {
                items.Add(item);
            }
        }

        var summaries = await ItemEndpoints.ToSummariesAsync(items, images, cancellationToken, ids.ToHashSet());
        return Results.Ok(PagedResult.Create(summaries, request, total));
    }

    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}
