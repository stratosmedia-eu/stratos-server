// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.RatingGroups;
using Stratos.Core.RatingGroups.Commands;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.RatingGroups;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/accounts/me/rating-groups</c>: the rating groups of the signed-in account (DECISIONS.md D-13). Only for
/// its account admins, and only ever its own account: there is no <c>/accounts/{id}/…</c> form, a server admin uses the
/// same route after signing in to the account.
/// </summary>
internal static class RatingGroupEndpoints
{
    /// <summary>Maps the rating group endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapRatingGroupEndpoints(this RouteGroupBuilder api)
    {
        var groups = api.MapGroup("/accounts/me/rating-groups").WithTags("Account").RequireAuthorization(AuthPolicies.AccountAdmin);
        groups.MapGet("/", ListAsync)
            .WithSummary("List the rating groups")
            .WithDescription("The rating groups of the signed-in account, oldest first, each with the profiles that are in it.")
            .Produces<IReadOnlyList<RatingGroupDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        groups.MapGet("/{groupId:guid}", GetAsync)
            .WithSummary("Get a rating group")
            .Produces<RatingGroupDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapPost("/", CreateAsync)
            .WithSummary("Add a rating group")
            .WithDescription("An age cap in years (omitted for none), a policy for unrated items (hide by default), and libraries the group's profiles never see.")
            .Produces<RatingGroupDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapPut("/{groupId:guid}", UpdateAsync)
            .WithSummary("Change a rating group")
            .WithDescription("Replaces every value of the group. Its profiles stay in it.")
            .Produces<RatingGroupDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapDelete("/{groupId:guid}", DeleteAsync)
            .WithSummary("Remove a rating group")
            .WithDescription("Its profiles are left in no group, so they are unrestricted again.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapPut("/{groupId:guid}/profiles/{profileId:guid}", AssignAsync)
            .WithSummary("Put a profile in a rating group")
            .WithDescription("A profile is in at most one group: it leaves the group it was in.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        groups.MapDelete("/{groupId:guid}/profiles/{profileId:guid}", UnassignAsync)
            .WithSummary("Take a profile out of a rating group")
            .WithDescription("A profile that is in another group, or in none, is left as it is.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, IRatingGroupStore groups, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? Results.Ok((await groups.ListAsync(accountId, cancellationToken)).Select(group => group.ToDto()).ToArray())
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> GetAsync(Guid groupId, ClaimsPrincipal user, IRatingGroupStore groups, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return await groups.GetAsync(accountId, groupId, cancellationToken) is { } group
            ? Results.Ok(group.ToDto())
            : ProblemResult.From(RatingGroupErrors.NotFound(groupId));
    }

    private static async Task<IResult> CreateAsync(ClaimsPrincipal user, RatingGroupRequest request, SaveRatingGroupHandler handler, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var created = await handler.CreateAsync(accountId, request, cancellationToken);
        return created.IsFailure
            ? ProblemResult.From(created.Error)
            : Results.Created($"{ApiEndpoints.V1Prefix}/accounts/me/rating-groups/{created.Value.Id}", created.Value.ToDto());
    }

    private static async Task<IResult> UpdateAsync(Guid groupId, ClaimsPrincipal user, RatingGroupRequest request, SaveRatingGroupHandler handler, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var updated = await handler.UpdateAsync(accountId, groupId, request, cancellationToken);
        return updated.IsFailure ? ProblemResult.From(updated.Error) : Results.Ok(updated.Value.ToDto());
    }

    private static async Task<IResult> DeleteAsync(Guid groupId, ClaimsPrincipal user, SaveRatingGroupHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.DeleteAsync(accountId, groupId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> AssignAsync(Guid groupId, Guid profileId, ClaimsPrincipal user, RatingGroupMembershipHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.AssignAsync(accountId, groupId, profileId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> UnassignAsync(Guid groupId, Guid profileId, ClaimsPrincipal user, RatingGroupMembershipHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.UnassignAsync(accountId, groupId, profileId, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);
}
