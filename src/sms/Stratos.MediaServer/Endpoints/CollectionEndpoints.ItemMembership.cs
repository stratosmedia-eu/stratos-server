// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Collections;

namespace Stratos.MediaServer.Endpoints;

internal static partial class CollectionEndpoints
{
    private static void MapItemCollections(RouteGroupBuilder api) => api
        .MapGet("/items/{id:guid}/collections", ListForItemAsync)
        .WithTags("Collections")
        .RequireAuthorization(AuthPolicies.Viewer)
        .WithSummary("List the collections an item belongs to")
        .WithDescription("The profile's visible manual and automatic collections for this item, by sort name. An episode uses its series. An item without memberships returns an empty list. A missing or hidden item is a 404.")
        .Produces<IReadOnlyList<CollectionDto>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<IResult> ListForItemAsync(Guid id, ClaimsPrincipal user, ICollectionQueries queries, CancellationToken cancellationToken)
    {
        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var items = await queries.ListContainingItemAsync(id, editor.ProfileId, cancellationToken);
        return items is null ? ProblemResult.From(MediaItemErrors.NotFound(id)) : Results.Ok<IReadOnlyList<CollectionDto>>(items);
    }
}
