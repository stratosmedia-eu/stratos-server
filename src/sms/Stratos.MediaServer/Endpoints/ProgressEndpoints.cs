// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Playback;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Progress;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps what a profile reports about its own playback: <c>/api/v1/accounts/me/progress</c> and <c>/accounts/me/played/{itemId}</c> (PROG-01).</summary>
internal static class ProgressEndpoints
{
    /// <summary>Maps the progress endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapProgressEndpoints(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/accounts/me").WithTags("Progress").RequireAuthorization(AuthPolicies.Viewer);
        me.MapPost("/progress", ReportAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("Report playback progress")
            .WithDescription(
                "Where the profile is in an item (`itemId`, `positionMs`, `isPaused`). Clients report every few seconds and when playback pauses or ends. "
                + "At 90 % of the duration the item is played and its position resets; under 2 minutes it counts as not started. "
                + "The server writes at most once per 10 seconds per item, except for pause and played. "
                + "For a file-relative report on a stacked film, the server probes earlier files when their running times are missing. "
                + "Answers 204 when accepted or 422 if the probe cannot determine a required running time.");
        me.MapGet("/progress/{itemId:guid}", GetAsync)
            .Produces<UserItemDataDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the profile's progress for one item")
            .WithDescription(
                "Position, played state and `lastPlayedAt` of the profile for the item (zero, not played, no `lastPlayedAt` when never played). "
                + "A client that merges several servers asks each one and continues on the server with the most recent `lastPlayedAt`. "
                + "404 for an item that does not exist or that the profile may not see.");
        me.MapPost("/played/{itemId:guid}", MarkPlayedAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Mark an item as played")
            .WithDescription("Marks the item played for the profile and forgets its position. Answers 204.");
        me.MapDelete("/played/{itemId:guid}", MarkUnplayedAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Mark an item as not played")
            .WithDescription("Marks the item not played for the profile and forgets its position. Answers 204.");
        return api;
    }

    private static async Task<IResult> ReportAsync(ClaimsPrincipal user, ProgressReport report, ReportProgressHandler handler, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await handler.HandleAsync(profileId, report, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.Forbidden);

    private static async Task<IResult> GetAsync(Guid itemId, ClaimsPrincipal user, GetItemProgressHandler handler, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await handler.HandleAsync(profileId, itemId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.Forbidden);

    private static async Task<IResult> MarkPlayedAsync(Guid itemId, ClaimsPrincipal user, SetPlayedHandler handler, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await handler.MarkPlayedAsync(profileId, itemId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.Forbidden);

    private static async Task<IResult> MarkUnplayedAsync(Guid itemId, ClaimsPrincipal user, SetPlayedHandler handler, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await handler.MarkUnplayedAsync(profileId, itemId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.Forbidden);

    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}
