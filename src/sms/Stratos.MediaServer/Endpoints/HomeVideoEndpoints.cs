// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.HomeVideos;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// The home videos section (HOMEVID-01): the home videos the profile may see, grouped by folder and sorted by when they
/// were recorded. A private library of another account is simply not there. The videos play through the item routes.
/// </summary>
internal static class HomeVideoEndpoints
{
    /// <summary>Maps <c>GET /api/v1/home-videos</c>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapHomeVideoEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/home-videos", ListAsync)
            .WithTags("Home videos")
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<IReadOnlyList<HomeVideoFolderDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List home videos by folder")
            .WithDescription("Query: libraryId (optional). Folders with their videos, oldest first. Only the home-video libraries the profile's account owns or was given by their owner.");
        return api;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, IHomeVideoQueries queries, CancellationToken cancellationToken, Guid? libraryId = null) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            ? Results.Ok(await queries.ListAsync(profileId, libraryId, cancellationToken))
            : ProblemResult.From(AuthErrors.InvalidToken);
}
