// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Commands;
using Stratos.Core.Results;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Sdk.Collections;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>Maps Jellyfin collection edits (CAPI-38) to the native collection commands and their permissions.</summary>
internal static class CompatCollectionEndpoints
{
    /// <summary>Maps the routes below the compatibility group.</summary>
    /// <param name="compat">The compatibility routes.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        var group = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        group.MapPost("/Collections", CreateAsync);
        group.MapPost("/Collections/{collectionId:guid}/Items", AddItemsAsync);
        group.MapDelete("/Collections/{collectionId:guid}/Items", RemoveItemsAsync);
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ClaimsPrincipal user,
        [FromServices] CreateCollectionHandler handler,
        CancellationToken cancellationToken)
    {
        if (ReadIds(request.Query) is not { } itemIds)
        {
            return Results.BadRequest();
        }

        var command = new CreateCollectionRequest(request.Query["Name"].ToString(), ItemIds: itemIds);
        var created = await handler.HandleAsync(command, Editor(user), cancellationToken);
        return created.IsSuccess
            ? Results.Json(new { created.Value.Id }, CompatJson.Options)
            : ToErrorResult(created.Error);
    }

    private static async Task<IResult> AddItemsAsync(
        Guid collectionId,
        HttpRequest request,
        ClaimsPrincipal user,
        [FromServices] AddCollectionItemsHandler handler,
        CancellationToken cancellationToken)
    {
        if (ReadIds(request.Query) is not { Length: > 0 } itemIds)
        {
            return Results.BadRequest();
        }

        var added = await handler.HandleAsync(collectionId, new AddCollectionItemsRequest(itemIds), Editor(user), cancellationToken);
        return added.IsSuccess ? Results.NoContent() : ToErrorResult(added.Error);
    }

    private static async Task<IResult> RemoveItemsAsync(
        Guid collectionId,
        HttpRequest request,
        ClaimsPrincipal user,
        [FromServices] RemoveCollectionItemHandler handler,
        CancellationToken cancellationToken)
    {
        if (ReadIds(request.Query) is not { Length: > 0 } itemIds)
        {
            return Results.BadRequest();
        }

        var removed = await handler.RemoveItemsAsync(collectionId, itemIds, Editor(user), cancellationToken);
        return removed.IsSuccess ? Results.NoContent() : ToErrorResult(removed.Error);
    }

    private static Guid[]? ReadIds(IQueryCollection query)
    {
        var values = BrowseRequest.List(query, "Ids");
        var ids = new Guid[values.Count];
        for (var index = 0; index < values.Count; index++)
        {
            if (!Guid.TryParse(values[index], out ids[index]) || ids[index] == Guid.Empty)
            {
                return null;
            }
        }

        return ids;
    }

    private static CollectionEditor Editor(ClaimsPrincipal user) =>
        new(Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture), user.HasClaim(CompatClaims.Role, "serverAdmin"));

    private static IResult ToErrorResult(Error error) => error.Kind switch
    {
        ErrorKind.Validation => Results.BadRequest(),
        ErrorKind.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
        ErrorKind.NotFound => Results.NotFound(),
        _ => Results.StatusCode(StatusCodes.Status500InternalServerError),
    };
}
