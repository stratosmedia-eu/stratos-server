// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Jobs;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the admin endpoints for rating normalization.</summary>
internal static class RatingEndpoints
{
    /// <summary>Maps the unrated listing and backfill action below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapRatingEndpoints(this RouteGroupBuilder api)
    {
        var ratings = api.MapGroup("/system/ratings").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        ratings.MapGet("/unrated", ListUnratedAsync)
            .WithSummary("List items without a usable content rating")
            .WithDescription("Lists items with no normalized minimum age in any country's rating, ordered by title. Paged with page and pageSize (up to 100).")
            .Produces<PagedResult<UnratedItem>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        ratings.MapPost("/backfill", EnqueueBackfillAsync)
            .WithSummary("Refresh metadata for unrated items")
            .WithDescription("Queues a low-priority background job to refresh metadata for items with no usable rating. The first pass is also queued once after the database upgrade.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static async Task<IResult> ListUnratedAsync(
        IUnratedItemQueries queries,
        CancellationToken cancellationToken,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]>
            {
                ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."],
            });
        }

        return Results.Ok(await queries.ListAsync(request, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<IResult> EnqueueBackfillAsync(IBackgroundJobQueue queue, CancellationToken cancellationToken)
    {
        await queue.EnqueueAsync(
            new BackgroundJobRequest(RatingsBackfillJobHandler.JobKind, Priority: BackgroundJobPriority.Low),
            cancellationToken).ConfigureAwait(false);
        return Results.Accepted();
    }
}
