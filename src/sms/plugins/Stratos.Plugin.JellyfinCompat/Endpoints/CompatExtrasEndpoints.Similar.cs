// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Items.Queries;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

internal static partial class CompatExtrasEndpoints
{
    private static void MapSimilar(RouteGroupBuilder extras)
    {
        extras.MapGet("/Items/{itemId:guid}/Similar", SimilarAsync);
        extras.MapGet("/Shows/{itemId:guid}/Similar", SimilarAsync);
        extras.MapGet("/Movies/{itemId:guid}/Similar", SimilarAsync);
    }

    private static async Task<IResult> SimilarAsync(
        Guid itemId, HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IServerDescription server,
        CancellationToken cancellationToken)
    {
        var limit = Math.Min(BrowseRequest.Limit(request.Query, IItemBrowseQueries.DefaultSimilarLimit) ?? IItemBrowseQueries.DefaultSimilarLimit,
            IItemBrowseQueries.MaxSimilarLimit);
        var page = await queries.ListSimilarAsync(itemId, Profile(user), limit, cancellationToken);
        if (page is null)
        {
            return Results.NotFound();
        }

        var mapper = new BaseItemMapper(server.Id.ToString("N", CultureInfo.InvariantCulture));
        var images = new ItemImages(page.Images);
        var withSources = CompatBrowseEndpoints.WantsSources(request.Query);
        var items = page.Items.Select(item => mapper.Map(item, images: images, withSources: withSources)).ToArray();
        return Results.Json(new QueryResult<BaseItemDto>(items, items.Length, 0), CompatJson.Options);
    }
}
