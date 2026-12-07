// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.Core.Invites.Commands;
using Stratos.Core.Invites;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Invites;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/invites</c> (PROF-01, DECISIONS.md D-14, D-16): the server admin makes, lists and withdraws invites;
/// anyone with a working code redeems one and gets an account of their own.
/// </summary>
internal static partial class InviteEndpoints
{
    /// <summary>The path of the invite link on the server; the code follows after <c>#</c>.</summary>
    public const string LinkPath = "/invite";

    /// <summary>Maps the invite endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapInviteEndpoints(this RouteGroupBuilder api)
    {
        var invites = api.MapGroup("/invites").WithTags("Invites");

        // Public by design: the code is the credential. The sign-in limit applies, stricter for callers outside (NET1-04).
        invites.MapPost("/redeem", RedeemAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<InviteRedeemedDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithSummary("Redeem an invite")
            .WithDescription("Creates the invited person's own account with the access the server admin chose; its first profile is the account admin. The code works once. Every reason a code does not work gets the same answer (invite.invalid).");

        var admin = invites.MapGroup(string.Empty).RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        admin.MapPost("/", CreateAsync)
            .Produces<InviteCreatedDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Make an invite")
            .WithDescription("A single-use invite for a household (every library, no stream limit) or a guest (chosen libraries). The answer holds the code and the link: the only time they are shown.");
        admin.MapGet("/", ListAsync)
            .Produces<PagedResult<InviteDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("List invites")
            .WithDescription("Every invite, newest first, with its status (pending, redeemed, expired, revoked). Paged (page, pageSize up to 100). Never shows a code.");
        admin.MapGet("/{id:guid}", GetAsync)
            .Produces<InviteDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get an invite");
        admin.MapDelete("/{id:guid}", RevokeAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Withdraw an invite")
            .WithDescription("The code stops working at once. The invite stays in the list as revoked. An invite that was used cannot be withdrawn: change or delete its account instead.");
        return api;
    }

    private static async Task<IResult> CreateAsync(
        CreateInviteRequest request,
        ClaimsPrincipal user,
        HttpContext context,
        CreateInviteHandler handler,
        IOptions<NetworkOptions> network,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var created = await handler.HandleAsync(request, accountId, cancellationToken);
        if (created.IsFailure)
        {
            return ProblemResult.From(created.Error);
        }

        var (invite, code) = created.Value;
        var logger = loggers.CreateLogger(typeof(InviteEndpoints));
        LogCreated(logger, invite.Id, accountId, invite.IsHousehold, invite.ExpiresAt);
        context.Response.Headers.CacheControl = "no-store";
        var link = $"{BaseUrl(context, network.Value)}{LinkPath}#{code}";
        return Results.Created($"{ApiEndpoints.V1Prefix}/invites/{invite.Id}", new InviteCreatedDto(invite.ToDto(time.GetUtcNow()), code, link));
    }

    private static async Task<IResult> ListAsync(IInviteStore store, TimeProvider time, CancellationToken cancellationToken, int page = PageRequest.FirstPage, int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."] });
        }

        var (invites, total) = await store.ListAsync(request, cancellationToken);
        var now = time.GetUtcNow();
        return Results.Ok(PagedResult.Create<InviteDto>([.. invites.Select(invite => invite.ToDto(now))], request, total));
    }

    private static async Task<IResult> GetAsync(Guid id, IInviteStore store, TimeProvider time, CancellationToken cancellationToken) =>
        await store.GetByIdAsync(id, cancellationToken) is { } invite
            ? Results.Ok(invite.ToDto(time.GetUtcNow()))
            : ProblemResult.From(InviteErrors.NotFound(id));

    private static async Task<IResult> RevokeAsync(Guid id, RevokeInviteHandler handler, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var revoked = await handler.HandleAsync(id, cancellationToken);
        if (revoked.IsSuccess)
        {
            var logger = loggers.CreateLogger(typeof(InviteEndpoints));
            LogRevoked(logger, id);
        }

        return revoked.ToHttpResult();
    }

    private static async Task<IResult> RedeemAsync(RedeemInviteRequest request, HttpContext context, RedeemInviteHandler handler, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var redeemed = await handler.HandleAsync(request, cancellationToken);
        var logger = loggers.CreateLogger(typeof(InviteEndpoints));
        if (redeemed.IsFailure)
        {
            if (redeemed.Error == InviteErrors.Invalid)
            {
                LogRefused(logger);
            }

            return ProblemResult.From(redeemed.Error);
        }

        var accountId = redeemed.Value.AccountId;
        LogRedeemed(logger, accountId);
        return Results.Created($"{ApiEndpoints.V1Prefix}/accounts/{redeemed.Value.AccountId}", redeemed.Value);
    }

    /// <summary>The address the invited person reaches the server at: the first external URL, else the one this request used.</summary>
    private static string BaseUrl(HttpContext context, NetworkOptions network) =>
        network.ExternalUrls.Select(url => url.Trim().TrimEnd('/')).FirstOrDefault(url => url.Length > 0)
        ?? $"{context.Request.Scheme}://{context.Request.Host}";

    [LoggerMessage(EventId = 41, Level = LogLevel.Information, Message = "Invite {InviteId} made by account {AccountId} (household: {IsHousehold}, works until {ExpiresAt:u}).")]
    private static partial void LogCreated(ILogger logger, Guid inviteId, Guid accountId, bool isHousehold, DateTimeOffset expiresAt);

    [LoggerMessage(EventId = 42, Level = LogLevel.Information, Message = "Invite {InviteId} withdrawn.")]
    private static partial void LogRevoked(ILogger logger, Guid inviteId);

    [LoggerMessage(EventId = 43, Level = LogLevel.Information, Message = "An invite was redeemed: new account {AccountId}.")]
    private static partial void LogRedeemed(ILogger logger, Guid accountId);

    [LoggerMessage(EventId = 44, Level = LogLevel.Information, Message = "An invite code that does not work was tried.")]
    private static partial void LogRefused(ILogger logger);
}
