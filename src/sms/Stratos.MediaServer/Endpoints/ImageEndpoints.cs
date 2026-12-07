// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Results;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/items/{id}/images</c> (VID-04.3): the list of an item's images with their BlurHash, and the image itself,
/// resized on request. An item the profile may not see answers exactly like one that does not exist (DECISIONS.md D-13).
/// </summary>
internal static class ImageEndpoints
{
    private const string Immutable = "private, max-age=31536000, immutable";

    // Without the tag in the URL a client cannot know the picture is still current, so it asks again after a day.
    private const string Revalidate = "private, max-age=86400, must-revalidate";

    /// <summary>Maps the image endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapImageEndpoints(this RouteGroupBuilder api)
    {
        var images = api.MapGroup("/items/{id:guid}/images").WithTags("Images");

        images.MapGet("/", ListAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List the images of an item")
            .WithDescription("Every image has a BlurHash, its size, and a URL that changes when the image changes.")
            .Produces<ImageInfoDto[]>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        images.MapMethods("/{type}", [HttpMethods.Get, HttpMethods.Head], GetAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Get an image of an item")
            .WithDescription(
                "type is primary, backdrop, logo, or thumb. Query: index (which backdrop, default 0), width and height (fit inside, never enlarged), "
                + "maxWidth, maxHeight, fillWidth, fillHeight, quality (1 to 100), tag (the tag from the list: allows a year of caching). "
                + "Answers WebP when the client accepts it. Sends an ETag; a second request with If-None-Match answers 304.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/jpeg")
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static async Task<IResult> ListAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries items, IItemImageStore store, CancellationToken cancellationToken)
    {
        if (!await IsVisibleAsync(id, user, items, cancellationToken))
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        var images = await store.ListAsync(id, cancellationToken);
        return Results.Ok(images.Select(ToDto).ToArray());
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        string type,
        HttpContext context,
        ClaimsPrincipal user,
        IItemBrowseQueries items,
        IImageService service,
        IPlaceholderImages placeholders,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ImageType>(type, ignoreCase: true, out var imageType) || !Enum.IsDefined(imageType))
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        // The visibility check comes first and is the same for a hidden item and a missing image.
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            || await items.GetAsync(id, profileId, cancellationToken) is not { } item)
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        // An item without a card picture answers its primary and thumb requests with the brand placeholder of its kind (BRD-11.2).
        var placeholder = imageType is ImageType.Primary or ImageType.Thumb && ItemPlaceholders.NameOf(item.Kind) is { } name
            ? (Func<ImageRequest, bool, Result<PreparedImage>>)((request, webP) => placeholders.Prepare(name, request, webP))
            : null;
        return await ServeAsync(context, id, imageType, service, cancellationToken, placeholder);
    }

    /// <summary>
    /// Answers a request for the image of an item or a collection (<paramref name="ownerId"/>): the original or a resized copy,
    /// with ETag, cache headers and 304. The caller has already checked that the person may see the owner.
    /// </summary>
    /// <param name="context">The request; the size and <c>tag</c> come from its query.</param>
    /// <param name="ownerId">The item's or collection's identifier.</param>
    /// <param name="imageType">The role.</param>
    /// <param name="service">Prepares the image.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <param name="placeholder">
    /// When set, what answers instead of a 404 when the owner has no such image at position 0 (BRD-11.2): it gets the size and
    /// whether the client accepts WebP.
    /// </param>
    /// <returns>The answer.</returns>
    internal static async Task<IResult> ServeAsync(
        HttpContext context,
        Guid ownerId,
        ImageType imageType,
        IImageService service,
        CancellationToken cancellationToken,
        Func<ImageRequest, bool, Result<PreparedImage>>? placeholder = null)
    {
        var query = context.Request.Query;
        var request = new ImageRequest
        {
            MaxWidth = Int(query, "maxWidth") ?? Int(query, "width"),
            MaxHeight = Int(query, "maxHeight") ?? Int(query, "height"),
            FillWidth = Int(query, "fillWidth"),
            FillHeight = Int(query, "fillHeight"),
            Quality = Int(query, "quality"),
        };
        var index = Math.Max(0, Int(query, "index") ?? 0);
        var prepared = await service.PrepareAsync(ownerId, imageType, index, request, AcceptsWebP(context.Request), requiredTag: null, cancellationToken);
        if (prepared.IsFailure && placeholder is not null && index == 0 && prepared.Error.Equals(ImageErrors.NotFound))
        {
            prepared = placeholder(request, AcceptsWebP(context.Request));
        }

        if (prepared.IsFailure)
        {
            return ProblemResult.From(prepared.Error);
        }

        var image = prepared.Value;
        var headers = context.Response.Headers;
        headers.ETag = image.ETag;
        headers.LastModified = image.LastModified.ToString("R", CultureInfo.InvariantCulture);
        headers.Vary = HeaderNames.Accept;
        headers.XContentTypeOptions = "nosniff";
        var tag = query["tag"].ToString();
        headers.CacheControl = tag.Length > 0 && image.ETag.StartsWith($"\"{tag}", StringComparison.Ordinal) ? Immutable : Revalidate;

        if (Matches(context.Request.Headers.IfNoneMatch.ToString(), image.ETag))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        var opened = await image.OpenAsync(cancellationToken);
        return opened.IsFailure ? ProblemResult.From(opened.Error) : Results.Stream(opened.Value, image.ContentType);
    }

    private static async Task<bool> IsVisibleAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries items, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
        && await items.GetAsync(id, profileId, cancellationToken) is not null;

    /// <summary>
    /// The images of an item as clients get them: its own, or, when it has no card picture, the brand placeholder of its
    /// kind with <see cref="ImageInfoDto.Placeholder"/> set (BRD-11.2).
    /// </summary>
    /// <param name="itemId">The item.</param>
    /// <param name="kind">The item's kind.</param>
    /// <param name="images">The item's own images.</param>
    /// <returns>The image list.</returns>
    internal static ImageInfoDto[] WithPlaceholder(Guid itemId, ItemKind kind, ImageInfoDto[] images)
    {
        if (!ItemPlaceholders.IsNeeded(kind, images.Select(image => image.Type), out var name) || ItemPlaceholders.Describe(name) is not { } picture)
        {
            return images;
        }

        var role = ItemPlaceholders.RoleOf(name);
        var type = JsonNamingPolicy.CamelCase.ConvertName(role.ToString());
        var url = FormattableString.Invariant($"/api/v1/items/{itemId}/images/{type}?tag={ItemPlaceholders.TagOf(name)}");
        return [.. images, new ImageInfoDto(role, url, picture.BlurHash, picture.Width, picture.Height) { Placeholder = true }];
    }

    internal static ImageInfoDto ToDto(ItemImage image)
    {
        var type = JsonNamingPolicy.CamelCase.ConvertName(image.Type.ToString());
        var url = FormattableString.Invariant($"/api/v1/items/{image.ItemId}/images/{type}?tag={image.Tag}")
            + (image.Position > 0 ? FormattableString.Invariant($"&index={image.Position}") : string.Empty);
        return new ImageInfoDto(image.Type, url, image.BlurHash, image.Width, image.Height);
    }

    private static int? Int(IQueryCollection query, string name) =>
        int.TryParse(query[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool AcceptsWebP(HttpRequest request) =>
        request.Headers.Accept.ToString().Contains("image/webp", StringComparison.OrdinalIgnoreCase);

    // If-None-Match: a list of entity tags (weak ones count the same for GET) or "*".
    private static bool Matches(string header, string etag) =>
        header.Length > 0
        && (header.Trim() == "*"
            || header.Split(',').Select(part => part.Trim()).Any(part => string.Equals(part.StartsWith("W/", StringComparison.Ordinal) ? part[2..] : part, etag, StringComparison.Ordinal)));
}
