// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items.Images;
using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Sdk;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The image routes (JFC-03.3): <c>/Items/{id}/Images/{type}</c> and <c>/Items/{id}/Images/{type}/{index}</c>, GET and HEAD, mapped
/// onto the image service (VID-04).
/// </summary>
/// <remarks>
/// <para>
/// <b>Who may ask.</b> Jellyfin's apps load images as plain URLs (an <c>img</c> tag or an image loader cannot always send a header),
/// and Jellyfin answers them without a sign-in. Stratos answers a request in one of two ways. With a valid token the
/// visibility filter applies like on every other route: an item the profile may not see is a 404, like a missing one (D-13).
/// Without a token the request is served only if its <c>tag</c> is the item's current image tag: the tag is a hash the
/// server hands out in the item lists, so only someone who could list the item knows it, and a hidden item is a 404 for anyone
/// without it. A request with neither token nor a matching tag is a 404 (not a 401, so that nothing shows which items exist), except during the
/// transition (CAPI-10, <see cref="JellyfinCompatOptions.ImagesByIdEnabled"/>): then an item of a library that every account may see is served by identifier alone.
/// </para>
/// <para>
/// Types: Primary, Backdrop (with the index), Thumb, Logo. A Primary request for an item that has no primary image gets
/// its thumb (an episode's still); an item with neither gets the brand placeholder of its kind (BRD-11.3), also without a
/// sign-in when the tag is the placeholder's tag (it names the picture, not the item). Any other Jellyfin type (Banner, Art, Disc, Box…) is a 404. Parameters: <c>maxWidth</c>,
/// <c>maxHeight</c>, <c>width</c> and <c>height</c> (all fit inside and never enlarge), <c>fillWidth</c>, <c>fillHeight</c>,
/// <c>quality</c>, <c>tag</c>. <c>format</c>, <c>blur</c>, <c>percentPlayed</c> and the like are ignored.
/// </para>
/// </remarks>
internal static class CompatImageEndpoints
{
    private const string Immutable = "private, max-age=31536000, immutable";
    private const string Revalidate = "private, max-age=86400, must-revalidate";

    public static void Map(RouteGroupBuilder compat)
    {
        compat.MapMethods("/Items/{itemId:guid}/Images/{imageType}", [HttpMethods.Get, HttpMethods.Head],
            (Guid itemId, string imageType, HttpContext context, IItemBrowseQueries queries, [FromServices] ICollectionQueries collections, IImageService images, [FromServices] IPlaceholderImages placeholders, [FromServices] IOptions<JellyfinCompatOptions> options, [FromServices] IMediaItemRepository items, [FromServices] IContentAccessPolicy access, CancellationToken ct) =>
                ServeAsync(itemId, imageType, 0, context, queries, collections, images, placeholders, options.Value, items, access, ct)).AllowAnonymous();
        compat.MapMethods("/Items/{itemId:guid}/Images/{imageType}/{imageIndex:int}", [HttpMethods.Get, HttpMethods.Head],
            (Guid itemId, string imageType, int imageIndex, HttpContext context, IItemBrowseQueries queries, [FromServices] ICollectionQueries collections, IImageService images, [FromServices] IPlaceholderImages placeholders, [FromServices] IOptions<JellyfinCompatOptions> options, [FromServices] IMediaItemRepository items, [FromServices] IContentAccessPolicy access, CancellationToken ct) =>
                ServeAsync(itemId, imageType, imageIndex, context, queries, collections, images, placeholders, options.Value, items, access, ct)).AllowAnonymous();
    }

    private static async Task<IResult> ServeAsync(
        Guid itemId,
        string imageType,
        int index,
        HttpContext context,
        IItemBrowseQueries queries,
        ICollectionQueries collections,
        IImageService images,
        IPlaceholderImages placeholders,
        JellyfinCompatOptions options,
        IMediaItemRepository items,
        IContentAccessPolicy access,
        CancellationToken cancellationToken)
    {
        if (index < 0 || !TryParseType(imageType, out var type))
        {
            return Results.NotFound();
        }

        var query = context.Request.Query;
        var tag = query["tag"].ToString();
        string? requiredTag = null;
        string? placeholder = null;
        var signedIn = await context.AuthenticateAsync(CompatAuthenticationHandler.SchemeName);
        if (signedIn.Succeeded && Guid.TryParse(signedIn.Principal.FindFirstValue(CompatClaims.Profile), out var profile))
        {
            var item = await queries.GetAsync(itemId, profile, cancellationToken);
            if (item is null && await collections.GetAsync(itemId, profile, false, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            placeholder = item is null ? null : ItemPlaceholders.NameOf(item.Kind);
        }
        else if (ItemPlaceholders.TryParseTag(tag, out var tagged))
        {
            // A placeholder tag names a picture, never an item: every identifier gets the same answer, so serving it
            // without a sign-in shows nothing about which items exist (BRD-11.3).
            placeholder = tagged;
            requiredTag = tag;
        }
        else if (tag.Length == 0)
        {
            // CAPI-10, transition only: Jellyfin's apps ask by identifier alone. Items of a private library stay a 404.
            if (!options.ImagesByIdEnabled || !await IsPublicAsync(itemId, items, access, cancellationToken))
            {
                return Results.NotFound();
            }
        }
        else
        {
            requiredTag = tag;
        }

        var request = new ImageRequest
        {
            MaxWidth = Int(query, "maxWidth") ?? Int(query, "width"),
            MaxHeight = Int(query, "maxHeight") ?? Int(query, "height"),
            FillWidth = Int(query, "fillWidth"),
            FillHeight = Int(query, "fillHeight"),
            Quality = Int(query, "quality"),
        };
        var webP = context.Request.Headers.Accept.ToString().Contains("image/webp", StringComparison.OrdinalIgnoreCase);
        var prepared = await images.PrepareAsync(itemId, type, index, request, webP, requiredTag, cancellationToken);
        if (prepared.IsFailure && type == ImageType.Primary && index == 0)
        {
            // An episode's still is its "Primary" on Jellyfin; Stratos keeps it as the thumb.
            prepared = await images.PrepareAsync(itemId, ImageType.Thumb, 0, request, webP, requiredTag, cancellationToken);
        }

        if (prepared.IsFailure && placeholder is not null && index == 0 && type is ImageType.Primary or ImageType.Thumb)
        {
            prepared = placeholders.Prepare(placeholder, request, webP);
        }

        if (prepared.IsFailure)
        {
            return Results.NotFound();
        }

        var image = prepared.Value;
        var headers = context.Response.Headers;
        headers.ETag = image.ETag;
        headers.LastModified = image.LastModified.ToString("R", CultureInfo.InvariantCulture);
        headers.Vary = HeaderNames.Accept;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = tag.Length > 0 && image.ETag.StartsWith($"\"{tag}", StringComparison.Ordinal) ? Immutable : Revalidate;
        if (Matches(context.Request.Headers.IfNoneMatch.ToString(), image.ETag))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        var opened = await image.OpenAsync(cancellationToken);
        return opened.IsFailure ? Results.NotFound() : Results.Stream(opened.Value, image.ContentType);
    }

    // An identifier alone names no profile, so the per-profile filter (D-13) cannot run. Only an item of a library that every
    // account may see (not private, no account limited away from it) is served; collections, unknown identifiers and everything
    // else are a plain 404. Rating groups and block lists need a profile and cannot apply (accepted gap until CAPI-15).
    private static async Task<bool> IsPublicAsync(Guid itemId, IMediaItemRepository items, IContentAccessPolicy access, CancellationToken cancellationToken)
    {
        var item = await items.GetByIdAsync(itemId, cancellationToken);
        return item is not null && await access.CanEveryAccountSeeLibraryAsync(item.LibraryId, cancellationToken);
    }

    // Jellyfin's type names; a number or any other word (Banner, Art, Disc…) is not an image Stratos has.
    private static bool TryParseType(string text, out ImageType type)
    {
        type = default;
        return text.All(char.IsLetter) && Enum.TryParse(text, ignoreCase: true, out type);
    }

    private static int? Int(IQueryCollection query, string name) =>
        int.TryParse(query[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool Matches(string header, string etag) =>
        header.Length > 0
        && (header.Trim() == "*"
            || header.Split(',').Select(part => part.Trim()).Any(part => string.Equals(part.StartsWith("W/", StringComparison.Ordinal) ? part[2..] : part, etag, StringComparison.Ordinal)));
}
