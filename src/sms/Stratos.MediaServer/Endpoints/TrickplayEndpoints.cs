// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Stratos.Core.Items.Queries;
using Stratos.Core.Results;
using Stratos.Core.Trickplay;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/items/{id}/trickplay</c> (TRK-03): the layout of an item's scrub-preview sprites and the sheet images.
/// An item the profile may not see answers exactly like one without sprites (DECISIONS.md D-13).
/// </summary>
internal static class TrickplayEndpoints
{
    private const string Immutable = "private, max-age=31536000, immutable";
    private const string Revalidate = "private, max-age=86400, must-revalidate";

    private static readonly Error _notFound = Error.NotFound("trickplay.notFound", "The item has no scrub-preview sprites.");

    /// <summary>Maps the trickplay endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapTrickplayEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/items/{id:guid}/trickplay").WithTags("Trickplay");
        group.MapGet("/", GetAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<TrickplayDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the scrub-preview layout of an item")
            .WithDescription("intervalMs, thumbnailWidth/Height, columns × rows per sheet, thumbnailCount, sheetCount, and a tag. 404 trickplay.notFound when the item has no sprites yet, is hidden from the profile, or does not exist.");
        group.MapMethods("/{index:int}.webp", [HttpMethods.Get, HttpMethods.Head], (Guid id, int index, HttpContext context, ClaimsPrincipal user, IItemBrowseQueries items, ITrickplayReader reader, CancellationToken ct) =>
                SheetAsync(id, index, TrickplayImageFormat.WebP, context, user, items, reader, ct))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/webp")
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a sprite sheet as WebP")
            .WithDescription("Sheet index from 0. Pass tag (from the layout) to allow a year of caching. Sends an ETag; If-None-Match answers 304.");
        group.MapMethods("/{index:int}.jpg", [HttpMethods.Get, HttpMethods.Head], (Guid id, int index, HttpContext context, ClaimsPrincipal user, IItemBrowseQueries items, ITrickplayReader reader, CancellationToken ct) =>
                SheetAsync(id, index, TrickplayImageFormat.Jpeg, context, user, items, reader, ct))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/jpeg")
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a sprite sheet as JPEG")
            .WithDescription("The same sheet as JPEG, converted on first request. Same caching as the WebP sheet.");
        return api;
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries items, ITrickplayReader reader, CancellationToken cancellationToken) =>
        await IsVisibleAsync(id, user, items, cancellationToken) && await reader.GetAsync(id, cancellationToken) is { } info
            ? Results.Ok(info)
            : ProblemResult.From(_notFound);

    private static async Task<IResult> SheetAsync(
        Guid id,
        int index,
        TrickplayImageFormat format,
        HttpContext context,
        ClaimsPrincipal user,
        IItemBrowseQueries items,
        ITrickplayReader reader,
        CancellationToken cancellationToken)
    {
        if (!await IsVisibleAsync(id, user, items, cancellationToken) || await reader.GetSheetAsync(id, index, format, cancellationToken) is not { } sheet)
        {
            return ProblemResult.From(_notFound);
        }

        var headers = context.Response.Headers;
        headers.ETag = sheet.ETag;
        headers.XContentTypeOptions = "nosniff";
        var tag = context.Request.Query["tag"].ToString();
        headers.CacheControl = tag.Length > 0 && sheet.ETag.StartsWith(string.Create(CultureInfo.InvariantCulture, $"\"{tag}-"), StringComparison.Ordinal) ? Immutable : Revalidate;
        if (Matches(context.Request.Headers.IfNoneMatch.ToString(), sheet.ETag))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.File(sheet.Path, sheet.ContentType);
    }

    private static bool Matches(string header, string etag) =>
        header.Length > 0 && (header.Trim() == "*" || header.Split(',').Any(candidate => candidate.Trim().Replace("W/", string.Empty, StringComparison.Ordinal) == etag));

    private static async Task<bool> IsVisibleAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries items, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
        && await items.GetAsync(id, profileId, cancellationToken) is not null;
}
