// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Commands;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Results;
using Stratos.Core.Watchlist.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/collections</c> (COLL-01): named groups of titles from any library. A profile keeps its own private
/// collections; server admins manage the server collections every profile sees, each only with the titles it may see
/// (DECISIONS.md D-13).
/// </summary>
internal static partial class CollectionEndpoints
{
    /// <summary>Maps the collection endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapCollectionEndpoints(this RouteGroupBuilder api)
    {
        MapItemCollections(api);
        var collections = api.MapGroup("/collections").WithTags("Collections").RequireAuthorization(AuthPolicies.Viewer);

        collections.MapGet("/", ListAsync)
            .Produces<PagedResult<CollectionDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List collections")
            .WithDescription("The profile's own collections and the server collections that hold a title it may see (a server admin sees every server collection). By sort name; paged (page, pageSize up to 100). itemCount counts only the titles the profile may see.");
        collections.MapPost("/", CreateAsync)
            .Produces<CollectionDetailDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Make a collection")
            .WithDescription("owner is profile (the default, private to the profile) or server (server admins only, 403 collection.serverAdminOnly otherwise). order is release (the default) or manual. itemIds are the first titles in order; a title the profile may not see is a 404. 201 with the collection and its titles.");
        collections.MapGet("/{id:guid}", GetAsync)
            .Produces<CollectionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a collection with its titles")
            .WithDescription("The titles in the collection's order, only those the profile may see. 404 for another profile's collection and for a server collection with no title the profile may see.");
        collections.MapPut("/{id:guid}", UpdateAsync)
            .Produces<CollectionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Rename a collection")
            .WithDescription("Sets name, sortName (the name when omitted), overview (none when omitted) and order. Server collections: server admins only.");
        collections.MapMethods("/{id:guid}/image", [HttpMethods.Get, HttpMethods.Head], GetImageAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/jpeg")
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a collection's picture")
            .WithDescription("The collection's own picture, resized on request: width and height (fit inside, never enlarged), maxWidth, maxHeight, fillWidth, fillHeight, quality (1 to 100), tag (from the collection's image field: allows a year of caching). WebP when the client accepts it. ETag and 304 as for item images. 404 when the collection has no picture or does not exist for the profile.");
        collections.MapPut("/{id:guid}/image", SetImageAsync)
            .Produces<ImageInfoDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("Upload a collection's picture")
            .WithDescription("The body is the picture itself (JPEG, PNG or WebP, up to 10 MB; the kind is read from its first bytes, not from Content-Type). It replaces the collection's primary picture, also one from TMDb. Server collections: server admins only. 200 with the image field; 400 image.tooLarge; 422 image.unreadable.");
        collections.MapDelete("/{id:guid}/image", DeleteImageAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Remove a collection's picture")
            .WithDescription("Clients then show posters of its titles. 204, also when there was no picture.");
        collections.MapDelete("/{id:guid}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Delete a collection")
            .WithDescription("Its titles stay in their libraries.");
        collections.MapGet("/{id:guid}/play-queue", GetPlayQueueAsync)
            .Produces<CollectionPlayQueueDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("What to play for a collection")
            .WithDescription("itemIds: the titles with something to play that the profile may see, in the collection's order. startIndex and startPositionMs: the first title not yet played and where the profile stopped in it (0 and 0 when all are played, so playing again starts over). Titles that are only containers (a series) are not in the queue.");
        collections.MapPost("/{id:guid}/items", AddItemsAsync)
            .Produces<CollectionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Add titles to a collection")
            .WithDescription("itemIds go at index (0-based among the titles there; at the end when omitted). Titles already in it stay where they are. A collection holds at most 5,000 titles.");
        collections.MapDelete("/{id:guid}/items/{itemId:guid}", RemoveItemAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Remove a title from a collection")
            .WithDescription("From an automatic collection the title is removed for good: automation does not add it back.");
        collections.MapPut("/{id:guid}/items/order", ReorderAsync)
            .Produces<CollectionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Set the order of a collection's titles")
            .WithDescription("itemIds in their new order; titles left out follow in the order they had. The collection's order becomes manual.");
        return api;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user,
        ICollectionQueries queries,
        CancellationToken cancellationToken,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."] });
        }

        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return Results.Ok(await queries.ListAsync(editor.ProfileId, editor.IsServerAdmin, request, cancellationToken));
    }

    private static async Task<IResult> GetAsync(
        Guid id, ClaimsPrincipal user, ICollectionQueries queries, IItemBrowseQueries items, IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken)
    {
        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return await DetailAsync(id, editor, queries, items, images, artwork, watchlist, cancellationToken) is { } detail
            ? Results.Ok(detail)
            : ProblemResult.From(CollectionErrors.NotFound(id));
    }

    private static async Task<IResult> GetImageAsync(
        Guid id, HttpContext context, ClaimsPrincipal user, ICollectionQueries queries, IImageService service, CancellationToken cancellationToken)
    {
        // A collection the profile cannot see answers like one without a picture.
        if (!TryReadEditor(user, out var editor) || await queries.GetAsync(id, editor.ProfileId, editor.IsServerAdmin, cancellationToken) is null)
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        return await ImageEndpoints.ServeAsync(context, id, ImageType.Primary, service, cancellationToken);
    }

    private static async Task<IResult> SetImageAsync(Guid id, HttpRequest request, ClaimsPrincipal user, SetCollectionImageHandler handler, CancellationToken cancellationToken)
    {
        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var result = await handler.HandleAsync(id, request.Body, editor, cancellationToken);
        return result.IsFailure ? ProblemResult.From(result.Error) : Results.Ok(ToImageDto(result.Value));
    }

    private static async Task<IResult> DeleteImageAsync(Guid id, ClaimsPrincipal user, RemoveCollectionImageHandler handler, CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? (await handler.HandleAsync(id, editor, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    /// <summary>The collection with its own picture, when it has one.</summary>
    private static async Task<CollectionDto> WithImageAsync(CollectionDto collection, ICollectionAutomationStore artwork, CancellationToken cancellationToken)
    {
        var images = await artwork.ListImagesAsync(collection.Id, cancellationToken);
        return images.FirstOrDefault(image => image is { Type: ImageType.Primary, Position: 0 }) is { } primary
            ? collection with { Image = ToImageDto(primary) }
            : collection;
    }

    private static ImageInfoDto ToImageDto(ItemImage image) =>
        new(image.Type, CollectionImageUrl.For(image.ItemId, image.Tag), image.BlurHash, image.Width, image.Height);

    private static async Task<IResult> GetPlayQueueAsync(Guid id, ClaimsPrincipal user, ICollectionQueries queries, ICollectionPlayQueries playQueries, CancellationToken cancellationToken)
    {
        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return await queries.GetAsync(id, editor.ProfileId, editor.IsServerAdmin, cancellationToken) is null
            ? ProblemResult.From(CollectionErrors.NotFound(id))
            : Results.Ok(CollectionPlayback.BuildQueue(id, await playQueries.ListPlayableAsync(id, editor.ProfileId, cancellationToken)));
    }

    private static async Task<IResult> CreateAsync(
        CreateCollectionRequest request,
        ClaimsPrincipal user,
        CreateCollectionHandler handler,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken)
    {
        if (!TryReadEditor(user, out var editor))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var created = await handler.HandleAsync(request, editor, cancellationToken);
        if (created.IsFailure)
        {
            return ProblemResult.From(created.Error);
        }

        var id = created.Value.Id;
        return await DetailAsync(id, editor, queries, items, images, artwork, watchlist, cancellationToken) is { } detail
            ? Results.Created($"{ApiEndpoints.V1Prefix}/collections/{id}", detail)
            : ProblemResult.From(CollectionErrors.NotFound(id));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCollectionRequest request,
        ClaimsPrincipal user,
        UpdateCollectionHandler handler,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? await ToDetailResultAsync(await handler.HandleAsync(id, request, editor, cancellationToken), editor, queries, items, images, artwork, watchlist, cancellationToken)
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> DeleteAsync(Guid id, ClaimsPrincipal user, DeleteCollectionHandler handler, CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? (await handler.HandleAsync(id, editor, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> AddItemsAsync(
        Guid id,
        AddCollectionItemsRequest request,
        ClaimsPrincipal user,
        AddCollectionItemsHandler handler,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? await ToDetailResultAsync(await handler.HandleAsync(id, request, editor, cancellationToken), editor, queries, items, images, artwork, watchlist, cancellationToken)
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> RemoveItemAsync(
        Guid id, Guid itemId, ClaimsPrincipal user, RemoveCollectionItemHandler handler, CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? (await handler.HandleAsync(id, itemId, editor, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> ReorderAsync(
        Guid id,
        ReorderCollectionItemsRequest request,
        ClaimsPrincipal user,
        ReorderCollectionItemsHandler handler,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken) =>
        TryReadEditor(user, out var editor)
            ? await ToDetailResultAsync(await handler.HandleAsync(id, request, editor, cancellationToken), editor, queries, items, images, artwork, watchlist, cancellationToken)
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> ToDetailResultAsync(
        Result<Collection> result,
        CollectionEditor editor,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken)
    {
        if (result.IsFailure)
        {
            return ProblemResult.From(result.Error);
        }

        var id = result.Value.Id;
        return await DetailAsync(id, editor, queries, items, images, artwork, watchlist, cancellationToken) is { } detail
            ? Results.Ok(detail)
            : ProblemResult.From(CollectionErrors.NotFound(id));
    }

    /// <summary>The collection as the profile sees it: its titles in order, each through the visibility filter.</summary>
    private static async Task<CollectionDetailDto?> DetailAsync(
        Guid id,
        CollectionEditor editor,
        ICollectionQueries queries,
        IItemBrowseQueries items,
        IItemImageStore images,
        ICollectionAutomationStore artwork,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken)
    {
        if (await queries.GetAsync(id, editor.ProfileId, editor.IsServerAdmin, cancellationToken) is not { } plain)
        {
            return null;
        }

        var collection = await WithImageAsync(plain, artwork, cancellationToken);

        var itemIds = await queries.ListItemIdsAsync(id, editor.ProfileId, cancellationToken);
        if (itemIds.Count == 0)
        {
            return new CollectionDetailDto(collection, []);
        }

        var page = await items.QueryAsync(new BrowseQuery { ProfileId = editor.ProfileId, Recursive = true, Ids = itemIds }, cancellationToken);
        var byId = page.Items.ToDictionary(item => item.Id);
        BrowseItem[] ordered = [.. itemIds.Where(byId.ContainsKey).Select(itemId => byId[itemId])];
        var watched = await watchlist.ContainsAsync(editor.ProfileId, [.. ordered.Select(item => item.Id)], cancellationToken);
        return new CollectionDetailDto(collection, await ItemEndpoints.ToSummariesAsync(ordered, images, cancellationToken, watched));
    }

    private static bool TryReadEditor(ClaimsPrincipal user, out CollectionEditor editor)
    {
        var ok = Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId);
        editor = new CollectionEditor(profileId, user.HasClaim(StratosClaims.Role, "serverAdmin"));
        return ok;
    }
}
