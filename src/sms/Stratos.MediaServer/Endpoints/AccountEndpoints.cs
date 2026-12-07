// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using System.Security.Claims;
using Stratos.Core.Accounts.Queries;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/accounts</c>: the accounts (households) of the server, for server admins (AUTH-02.3, AUTH-05).</summary>
internal static class AccountEndpoints
{
    /// <summary>Maps the account endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var accounts = api.MapGroup("/accounts").WithTags("Accounts").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        accounts.MapGet("/", ListAsync)
            .WithSummary("List accounts")
            .WithDescription("The accounts of the server with their profiles, ordered by e-mail address. Paged (page, pageSize up to 100).")
            .Produces<PagedResult<AccountDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        accounts.MapGet("/{id:guid}", GetAsync)
            .WithSummary("Get an account")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        accounts.MapPost("/", CreateAsync)
            .WithSummary("Create an account")
            .WithDescription("A new household or guest account with its first profile. It never manages the server.")
            .Produces<AccountDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        accounts.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Change an account's limits")
            .WithDescription("Household or guest, stream limit (0 = none), rating country. A lower limit stops nothing that plays.")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        accounts.MapPut("/{id:guid}/libraries", SetLibrariesAsync)
            .WithSummary("Set an account's libraries")
            .WithDescription("Every library (also those added later), or the chosen ones. The hard boundary of what the account's profiles can see.")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        accounts.MapPost("/{id:guid}/transfer-ownership", TransferOwnershipAsync)
            .WithSummary("Transfer the server's ownership")
            .WithDescription("Makes the account {id} the owner of the server. Only the current owner may ask, and confirms with their own password. The old owner stays a server admin.")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        accounts.MapDelete("/{id:guid}", DeleteAsync)
            .WithSummary("Delete an account")
            .WithDescription("Deletes the account with its profiles and everything they own, and ends its sign-ins. Neither the owner nor the last server-admin account can be deleted.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return api;
    }

    private static async Task<IResult> ListAsync(IAccountQueries queries, CancellationToken cancellationToken, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        return request.IsValid
            ? Results.Ok(await queries.ListAsync(request, cancellationToken))
            : ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."] });
    }

    private static async Task<IResult> GetAsync(Guid id, IAccountQueries queries, CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(id, cancellationToken) is { } account ? Results.Ok(account) : ProblemResult.From(AccountErrors.NotFound(id));

    private static async Task<IResult> CreateAsync(CreateAccountRequest request, CreateAccountHandler handler, IAccountQueries queries, CancellationToken cancellationToken)
    {
        var created = await handler.HandleAsync(request, cancellationToken);
        if (created.IsFailure)
        {
            return ProblemResult.From(created.Error);
        }

        return Results.Created($"{ApiEndpoints.V1Prefix}/accounts/{created.Value}", await queries.GetByIdAsync(created.Value, cancellationToken));
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateAccountRequest request, UpdateAccountHandler handler, IAccountQueries queries, CancellationToken cancellationToken)
    {
        var updated = await handler.HandleAsync(id, request, cancellationToken);
        return updated.IsFailure ? ProblemResult.From(updated.Error) : Results.Ok(await queries.GetByIdAsync(id, cancellationToken));
    }

    private static async Task<IResult> SetLibrariesAsync(Guid id, SetLibraryAccessRequest request, SetLibraryAccessHandler handler, IAccountQueries queries, CancellationToken cancellationToken)
    {
        var set = await handler.HandleAsync(id, request, cancellationToken);
        return set.IsFailure ? ProblemResult.From(set.Error) : Results.Ok(await queries.GetByIdAsync(id, cancellationToken));
    }

    private static async Task<IResult> TransferOwnershipAsync(
        Guid id,
        TransferOwnershipRequest request,
        HttpContext context,
        TransferOwnershipHandler handler,
        IAccountQueries queries,
        IAuditWriter audit,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(StratosClaims.Subject), out var ownerId))
        {
            return ProblemResult.From(AccountErrors.NotOwner);
        }

        var caller = RequestOrigin.GetCaller(context);
        var transferred = await handler.HandleAsync(ownerId, id, request, caller.Address, cancellationToken);
        await audit.WriteAsync(
            AuditTrail.Basic,
            AuditEventTypes.OwnershipTransferred,
            transferred.IsSuccess ? AuditResult.Success : AuditResult.Failure,
            AuditActorKind.User,
            new AuditWriteOptions
            {
                ReasonCode = transferred.IsFailure ? transferred.Error.Code : null,
                ActorId = ownerId,
                SubjectType = "account",
                SubjectId = id,
                SourceIp = AuditIp.Truncate(caller.Address),
                DetailsJson = FormattableString.Invariant($"{{\"from\":\"{ownerId}\",\"to\":\"{id}\"}}"),
            },
            cancellationToken);
        return transferred.IsFailure ? ProblemResult.From(transferred.Error) : Results.Ok(await queries.GetByIdAsync(id, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(Guid id, DeleteAccountHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(id, cancellationToken)).ToHttpResult();
}
