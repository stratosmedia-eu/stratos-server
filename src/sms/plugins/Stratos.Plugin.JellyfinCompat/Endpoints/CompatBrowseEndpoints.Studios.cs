// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Stratos.Core.Items.Queries;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

internal static partial class CompatBrowseEndpoints
{
    private static async Task<IResult> GetStudiosAsync(
        HttpRequest request, ClaimsPrincipal user, [FromServices] IItemFacetQueries facets, IServerDescription server,
        CancellationToken cancellationToken)
    {
        var parameters = request.Query;
        var parent = BrowseRequest.Guid(parameters, "ParentId");
        var kinds = BrowseRequest.Kinds(parameters, BrowseRequest.VideoKinds);
        var startIndex = BrowseRequest.Int(parameters, "StartIndex") is > 0 and var start ? start : 0;
        if ((parameters.ContainsKey("ParentId") && parent is null) || kinds is null)
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        var (page, total) = await facets.ListStudiosAsync(
            new StudioBrowseQuery
            {
                ProfileId = Profile(user),
                ParentId = parent,
                Kinds = kinds,
                SearchTerm = parameters["SearchTerm"].ToString(),
                StartIndex = startIndex,
                Limit = BrowseRequest.Limit(parameters, null),
                IncludeTotalCount = !bool.TryParse(parameters["EnableTotalRecordCount"].ToString(), out var count) || count,
            },
            cancellationToken);
        var serverId = server.Id.ToString("N", CultureInfo.InvariantCulture);
        var items = page.Select(studio => new BaseItemDto(StudioIdOf(studio.Name), studio.Name, serverId, "Studio")
        {
            SortName = studio.Name,
            IsFolder = true,
            ChildCount = studio.ItemCount,
        }).ToArray();
        return Results.Json(new QueryResult<BaseItemDto>(items, total, startIndex), CompatJson.Options);
    }

    private static async Task<IReadOnlyList<string>?> ResolveStudioFilterAsync(
        IQueryCollection parameters, Guid profileId, IItemFacetQueries facets, CancellationToken cancellationToken)
    {
        if (!parameters.ContainsKey("Studios") && !parameters.ContainsKey("StudioIds"))
        {
            return null;
        }

        var names = BrowseRequest.PipeList(parameters, "Studios");
        var ids = BrowseRequest.PipeList(parameters, "StudioIds")
            .Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
        if (ids.Count == 0)
        {
            return names;
        }

        var (studios, _) = await facets.ListStudiosAsync(
            new StudioBrowseQuery { ProfileId = profileId, IncludeTotalCount = false }, cancellationToken);
        return [.. names, .. studios.Where(studio => ids.Contains(StudioIdOf(studio.Name))).Select(studio => studio.Name)];
    }

    // Stable across servers and providers. The studio prefix gives each normalized name its own ID space.
    private static Guid StudioIdOf(string name) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("stratos-studio:" + name.Trim().ToLowerInvariant())).AsSpan(0, 16));
}
