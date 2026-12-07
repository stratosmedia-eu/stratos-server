// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Photos.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Photos;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// The native photos API (PHOTO-01.2): the timeline by date taken and the albums. Mapped only while the photos plugin is
/// enabled (it is off by default). Every read is limited to the photo libraries the profile may see (D-13). A photo's
/// picture is served through the item image routes.
/// </summary>
internal static class PhotoEndpoints
{
    /// <summary>Maps the photo routes below <c>/api/v1/photos</c>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns>The photos group.</returns>
    public static RouteGroupBuilder MapPhotoEndpoints(this RouteGroupBuilder api)
    {
        var photos = api.MapGroup("/photos").WithTags("Photos").RequireAuthorization(AuthPolicies.Viewer);

        photos.MapGet("/timeline", TimelineAsync)
            .Produces<PagedResult<PhotoDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List photos by date taken")
            .WithDescription("Query: libraryId (optional), page, pageSize (up to 100). Newest first; photos without a date last.");
        photos.MapGet("/albums", AlbumsAsync)
            .Produces<IReadOnlyList<PhotoAlbumDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List photo albums")
            .WithDescription("Query: libraryId (optional). One album per folder, the one with the newest photo first.");
        return photos;
    }

    private static async Task<IResult> TimelineAsync(
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IPhotoQueries queries,
        IItemImageStore images,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more; pageSize is 1 to {PageRequest.MaxPageSize}."] });
        }

        if (await VisibleAsync(user, libraries, libraryId, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var (items, total) = await queries.ListTimelineAsync(visible, (int)request.Offset, request.PageSize, cancellationToken);
        var byItem = items.Count == 0 ? null : (await images.ListAsync([.. items.Select(photo => photo.Id)], cancellationToken)).ToLookup(image => image.ItemId);
        IReadOnlyList<PhotoDto> withImages = byItem is null
            ? items
            : [.. items.Select(photo => photo with { Images = [.. byItem[photo.Id].Where(image => image.Position == 0).Select(ImageEndpoints.ToDto)] })];
        return Results.Ok(PagedResult.Create(withImages, request, total));
    }

    private static async Task<IResult> AlbumsAsync(ClaimsPrincipal user, ILibraryQueries libraries, IPhotoQueries queries, CancellationToken cancellationToken, Guid? libraryId = null) =>
        await VisibleAsync(user, libraries, libraryId, cancellationToken) is { } visible
            ? Results.Ok(await queries.ListAlbumsAsync(visible, cancellationToken))
            : ProblemResult.From(AuthErrors.InvalidToken);

    // The photo libraries the profile may see, or the one asked for when it may see it (none when not); null without a profile.
    private static async Task<IReadOnlyCollection<Guid>?> VisibleAsync(ClaimsPrincipal user, ILibraryQueries libraries, Guid? libraryId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return null;
        }

        var photos = (await libraries.ListVisibleAsync(profileId, cancellationToken))
            .Where(library => library.MediaType == MediaType.Photo)
            .Select(library => library.Id);
        return [.. libraryId is { } only ? photos.Where(id => id == only) : photos];
    }
}
