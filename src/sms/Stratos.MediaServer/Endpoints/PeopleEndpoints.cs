// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Net.Http.Headers;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.People;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Images;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/items/{id}/people/{ordinal}/image</c> (VID-07): the picture of a person of an item. The server downloads it
/// from the metadata source once (through the outbound guard, D-25: clients never contact the source) and serves it resized.
/// An item the profile may not see answers exactly like a person without a picture (DECISIONS.md D-13).
/// </summary>
internal static class PeopleEndpoints
{
    /// <summary>Maps the people endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapPeopleEndpoints(this RouteGroupBuilder api)
    {
        api.MapMethods("/items/{id:guid}/people/{ordinal:int}/image", [HttpMethods.Get, HttpMethods.Head], ImageAsync)
            .WithTags("Images")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Get the picture of a person of an item")
            .WithDescription("ordinal is the person's place in the people of the item detail. Query: maxWidth, maxHeight, quality. WebP when the client accepts it. 404 image.notFound when the person has no picture. Sends an ETag; If-None-Match answers 304.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/jpeg")
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    /// <summary>Maps stored people to the DTOs of the item detail.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="people">The stored people.</param>
    /// <returns>The DTOs, in the same order; the picture is a path on this server, never the source's address.</returns>
    internal static IReadOnlyList<PersonDto> ToDtos(Guid itemId, IReadOnlyList<ItemPerson> people) =>
        [.. people.Select(person => new PersonDto(
            person.Name,
            person.Kind,
            person.Ordinal,
            person.Role,
            person.ImageUrl is null ? null : PortraitPath(itemId, person.Ordinal),
            person.Job,
            person.Department)
        {
            Id = person.PersonId,
        })];

    /// <summary>Gets the server-relative URL of a person portrait through a visible credit.</summary>
    /// <param name="itemId">The visible item's UUID.</param>
    /// <param name="ordinal">The person's position in its credits.</param>
    /// <returns>The native portrait URL.</returns>
    internal static string PortraitPath(Guid itemId, int ordinal) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/v1/items/{itemId}/people/{ordinal}/image");

    private static async Task<IResult> ImageAsync(
        Guid id,
        int ordinal,
        HttpContext context,
        ClaimsPrincipal user,
        IItemBrowseQueries items,
        IItemPeopleStore store,
        ImageOriginals originals,
        IImageProcessor processor,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            || await items.GetAsync(id, profileId, cancellationToken) is null
            || (await store.ListAsync(id, cancellationToken)).FirstOrDefault(each => each.Ordinal == ordinal) is not { ImageUrl: { } url })
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        var query = context.Request.Query;
        var request = new ImageRequest { MaxWidth = Int(query, "maxWidth") ?? Int(query, "width"), MaxHeight = Int(query, "maxHeight") ?? Int(query, "height"), Quality = Int(query, "quality") }.Normalize();
        var webP = context.Request.Headers.Accept.ToString().Contains("image/webp", StringComparison.OrdinalIgnoreCase);
        var etag = $"\"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{url}|{request.MaxWidth}|{request.MaxHeight}|{request.Quality}|{webP}"))))[..24]}\"";
        var headers = context.Response.Headers;
        headers.ETag = etag;
        headers.Vary = HeaderNames.Accept;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "private, max-age=86400, must-revalidate";
        if (context.Request.Headers.IfNoneMatch.ToString().Split(',').Any(part => part.Trim() == etag))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        var original = await originals.LoadAsync(ImageSource.Remote, null, url, refresh: false, cancellationToken);
        if (original.IsFailure)
        {
            return ProblemResult.From(ImageErrors.NotFound);
        }

        var format = webP ? ImageFormat.WebP : ImageFormat.Jpeg;
        var rendered = processor.Render(original.Value.Data, request, format);
        return rendered.IsFailure
            ? ProblemResult.From(ImageErrors.NotFound)
            : Results.Bytes(rendered.Value, webP ? "image/webp" : "image/jpeg");
    }

    private static int? Int(IQueryCollection query, string name) =>
        int.TryParse(query[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}
