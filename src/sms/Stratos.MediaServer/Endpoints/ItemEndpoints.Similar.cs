// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Endpoints;

internal static partial class ItemEndpoints
{
    private static void MapItemSimilar(this RouteGroupBuilder items) =>
        items.MapGet("/{id:guid}/similar", GetSimilarAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List similar items")
            .WithDescription("Ranks visible items of the same media type by shared genres, people and collections. The limit is 1 to 50 and defaults to 12. A visible video library has no recommendations. A missing or hidden source is a 404.")
            .Produces<IReadOnlyList<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<IResult> GetSimilarAsync(
        Guid id, int? limit, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > IItemBrowseQueries.MaxSimilarLimit)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = ["limit is 1 to 50."] });
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var page = await queries.ListSimilarAsync(id, profileId, limit ?? IItemBrowseQueries.DefaultSimilarLimit, cancellationToken);
        if (page is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var images = page.Images.ToLookup(image => image.ItemId);
        return Results.Ok<IReadOnlyList<MediaItemSummaryDto>>(
            [.. page.Items.Select(item => ToSummary(item, ImageEndpoints.WithPlaceholder(item.Id, item.Kind, [.. images[item.Id].Select(ImageEndpoints.ToDto)])))]);
    }
}
