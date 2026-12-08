// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Access;
using Stratos.Core.Auth;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

internal static partial class ItemEndpoints
{
    private static void MapItemStudios(this RouteGroupBuilder api) =>
        api.MapGet("/studios", ListStudiosAsync)
            .WithTags("Items")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List studios of films and shows")
            .WithDescription("Pages studio names in alphabetical order with a count of the visible items carrying each name. Use libraryId to limit the list to a library and type to select comma-separated item kinds.")
            .Produces<PagedResult<ItemStudioDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<IResult> ListStudiosAsync(
        ClaimsPrincipal user, IContentAccessPolicy policy, IItemFacetQueries facets, CancellationToken cancellationToken,
        Guid? libraryId = null, string? type = null, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        var errors = new Dictionary<string, string[]>();
        CheckPage(request, errors);
        var kinds = ParseKinds(type, [], errors);
        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (libraryId is { } library && !await policy.CanSeeLibraryAsync(profileId, library, cancellationToken))
        {
            return ProblemResult.From(LibraryErrors.NotFound(library));
        }

        var (items, total) = await facets.ListStudiosAsync(
            new StudioBrowseQuery { ProfileId = profileId, ParentId = libraryId, Kinds = kinds, StartIndex = request.Offset, Limit = request.PageSize },
            cancellationToken);
        return Results.Ok(PagedResult.Create(items.Select(studio => new ItemStudioDto(studio.Name, studio.ItemCount)).ToArray(), request, total));
    }
}
