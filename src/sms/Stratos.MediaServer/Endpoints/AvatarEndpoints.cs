// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the built-in profile avatars (PROF-09): the list, the pictures, and a profile's choice.</summary>
internal static class AvatarEndpoints
{
    private static readonly string[] Sizes = ["256", "512"];

    private static readonly string[] ResourceNames = typeof(AvatarEndpoints).Assembly.GetManifestResourceNames();

    /// <summary>Maps the avatar endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapAvatarEndpoints(this RouteGroupBuilder api)
    {
        var avatars = api.MapGroup("/avatars").WithTags("Avatars");
        avatars.MapGet("/", List)
            .RequireAuthorization()
            .WithSummary("List the built-in avatars")
            .WithDescription("The pictures a profile can choose from, each with a name and the address of its image.")
            .Produces<IReadOnlyList<AvatarDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // Anonymous: the image loaders of the clients send no token. The pictures are the same on every server.
        avatars.MapGet("/{size}/{file}", GetImage)
            .AllowAnonymous()
            .WithSummary("Get an avatar picture")
            .WithDescription("A WebP picture, 256 or 512 pixels square, named '{id}.webp'.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapPut("/profiles/{id:guid}/avatar", SetAsync)
            .RequireAuthorization()
            .WithTags("Avatars")
            .WithSummary("Change a profile's avatar")
            .WithDescription("Allowed for the profile itself and for an account admin of the profile's account.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static IResult List() =>
        Results.Ok(AvatarCatalog.Ids.Select(id => new AvatarDto(id, AvatarCatalog.NameOf(id), $"{ApiEndpoints.V1Prefix}/avatars/256/{id}.webp")).ToArray());

    private static IResult GetImage(string size, string file, HttpContext context)
    {
        const string extension = ".webp";
        if (!Sizes.Contains(size, StringComparer.Ordinal) || !file.EndsWith(extension, StringComparison.Ordinal)
            || !AvatarCatalog.Contains(file[..^extension.Length]))
        {
            return Results.NotFound();
        }

        // The embedded files keep their brand-set names ("avatar-01-ringed-ocean.webp"); the identifier is the part after the number.
        var resource = ResourceNames.FirstOrDefault(name => name.StartsWith($"avatars/{size}/avatar-", StringComparison.Ordinal)
            && name.EndsWith($"-{file}", StringComparison.Ordinal));
        var stream = resource is null ? null : typeof(AvatarEndpoints).Assembly.GetManifestResourceStream(resource);
        if (stream is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "public, max-age=86400";
        return Results.File(stream, "image/webp");
    }

    private static async Task<IResult> SetAsync(Guid id, ClaimsPrincipal user, SetAvatarRequest request, SetProfileAvatarHandler handler, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _) || !Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var callerProfileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return (await handler.HandleAsync(accountId, callerProfileId, id, request.AvatarKey, cancellationToken)).ToHttpResult();
    }
}
