// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Playback;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;

namespace Stratos.MediaServer.Endpoints;

/// <summary>"Continue watching" housekeeping (CAPI-13): hiding an item from the profile's row.</summary>
internal static class ContinueEndpoints
{
    /// <summary>Maps the continue endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapContinueEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/accounts/me/continue").WithTags("Continue").RequireAuthorization(AuthPolicies.Viewer);

        group.MapPut("/{itemId:guid}/hidden", HideAsync)
            .WithSummary("Hide an item from Continue watching")
            .WithDescription("Takes the item out of the profile's Continue watching row; its position stays. The item comes back by itself when the profile plays it again. Answers 204; an item the profile may not see is a 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{itemId:guid}/hidden", UnhideAsync)
            .WithSummary("Show an item in Continue watching again")
            .WithDescription("Undoes the hide. Answers 204 also when the item was not hidden.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> HideAsync(Guid itemId, ClaimsPrincipal user, HideFromContinueHandler handler, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            ? (await handler.HideAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> UnhideAsync(Guid itemId, ClaimsPrincipal user, HideFromContinueHandler handler, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId)
            ? (await handler.UnhideAsync(profileId, itemId, cancellationToken).ConfigureAwait(false)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);
}
