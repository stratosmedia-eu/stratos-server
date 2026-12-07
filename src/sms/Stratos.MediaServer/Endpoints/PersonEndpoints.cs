// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.People.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>The person page (VID-08.2c): a person's record, and the filmography as its own paged route.</summary>
internal static class PersonEndpoints
{
    /// <summary>Maps the person endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapPersonEndpoints(this RouteGroupBuilder api)
    {
        var people = api.MapGroup("/people").WithTags("People");

        people.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Get a person")
            .WithDescription("The person's record: biography, dates, birthplace, main department, identifiers and social links (links only). A person with no credit on an item the profile may see is a 404. The record is fetched from TMDb once, and again after six months.")
            .Produces<PersonDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        people.MapGet("/{id:guid}/credits", CreditsAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List a person's credits")
            .WithDescription("The filmography: the items the profile may see that credit the person. Query: page (default 1), pageSize (1 to 100, default 20). Ordered by title.")
            .Produces<PagedResult<PersonCreditDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, PersonDetailHandler handler, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var result = await handler.GetAsync(profileId, id, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return ProblemResult.From(result.Error);
        }

        var record = result.Value;
        return Results.Ok(new PersonDetailDto(
            record.Id,
            record.Name,
            record.Biography,
            record.BirthDate,
            record.DeathDate,
            record.Birthplace,
            record.MainDepartment,
            record.ExternalIds.Count == 0 ? null : record.ExternalIds,
            record.SocialLinks.Count == 0 ? null : record.SocialLinks));
    }

    private static async Task<IResult> CreditsAsync(Guid id, ClaimsPrincipal user, PersonCreditsHandler handler, CancellationToken cancellationToken, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["pageSize"] = [$"pageSize is 1 to {PageRequest.MaxPageSize}, page is 1 or more."] });
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var result = await handler.ListAsync(profileId, id, (int)request.Offset, request.PageSize, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return ProblemResult.From(result.Error);
        }

        var (credits, total) = result.Value;
        var items = credits.Select(credit => new PersonCreditDto(credit.ItemId, credit.Title, credit.Kind, credit.Year, credit.Role, credit.Job, credit.Department)).ToArray();
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)request.PageSize);
        return Results.Ok(new PagedResult<PersonCreditDto>(items, request.Page, request.PageSize, total, totalPages));
    }

    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}
