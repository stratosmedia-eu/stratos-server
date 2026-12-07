// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Accounts.Queries;
using Stratos.Core.Auth;
using Stratos.Core.Preferences;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/accounts/me</c>: what the signed-in caller may read about its own account.</summary>
internal static class MyAccountEndpoints
{
    /// <summary>Maps the endpoints of the signed-in account below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapMyAccountEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/accounts").WithTags("Account");
        group.MapGet("/me", GetMeAsync)
            .RequireAuthorization()
            .WithSummary("Get the signed-in account")
            .WithDescription("The signed-in account with its profiles, for the profile picker. No password or PIN hash, only whether a profile has a PIN.")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/me/shell-layout", GetShellLayoutAsync)
            .RequireAuthorization()
            .WithSummary("Get the profile's shell layout")
            .WithDescription("Which edge the bar sits on (top or bottom) and which side the rail sits on (left or right) for the signed-in profile; the defaults are top and left.")
            .Produces<ShellLayoutDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPut("/me/shell-layout", SetShellLayoutAsync)
            .RequireAuthorization()
            .WithSummary("Set the profile's shell layout")
            .WithDescription("Stores the signed-in profile's choice with its other preferences. Bar: top or bottom. Rail: left or right.")
            .Produces<ShellLayoutDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/me/subtitle-style", GetSubtitleStyleAsync)
            .RequireAuthorization()
            .WithSummary("Get the profile's subtitle style")
            .WithDescription("The subtitle size (small, medium, large) and style preset (shadow, box, contrast, inverse) of the signed-in profile; the defaults are medium and shadow.")
            .Produces<SubtitleStyleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPut("/me/subtitle-style", SetSubtitleStyleAsync)
            .RequireAuthorization()
            .WithSummary("Set the profile's subtitle style")
            .WithDescription("Stores the signed-in profile's choice with its other preferences. Size: small, medium or large. Style: shadow, box, contrast or inverse.")
            .Produces<SubtitleStyleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // PROF-12: any signed-in profile of the account may set the first PIN of a profile that has none (only while the account
        // has a kids profile); it never changes or removes a PIN, so it needs no admin right.
        group.MapPut("/me/profiles/{id:guid}/pin/first", SetFirstPinAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Set a profile's first PIN")
            .WithDescription("The step a client shows when a profile without a PIN is picked in an account that has a kids profile (PROF-12). Sets the PIN (4 to 8 digits); refused with a conflict when the profile already has one or the account has no kids profile, and with 403 when the token holds another profile and its role is no account admin.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Household management by the account's own admins (D-14): never another account's profiles.
        var profiles = group.MapGroup("/me/profiles").RequireAuthorization(AuthPolicies.AccountAdmin);
        profiles.MapPost("/", CreateProfileAsync)
            .WithSummary("Add a profile")
            .WithDescription("Adds a profile to the signed-in account. Names are unique in the account; a child's profile is never an account admin.")
            .Produces<ProfileDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        profiles.MapPut("/{id:guid}", UpdateProfileAsync)
            .WithSummary("Change a profile")
            .Produces<ProfileDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        profiles.MapDelete("/{id:guid}", DeleteProfileAsync)
            .WithSummary("Remove a profile")
            .WithDescription("Removes the profile with its history. The account keeps at least one account admin.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        profiles.MapPut("/{id:guid}/pin", SetPinAsync)
            .WithSummary("Set a profile's PIN")
            .WithDescription("Sets or changes the PIN (4 to 8 digits), or removes it when none is sent. A new PIN also ends a PIN lock.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        profiles.MapPost("/{id:guid}/pin/unlock", UnlockPinAsync)
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Unlock a profile's PIN")
            .WithDescription("Ends a PIN lock at once with the account's password.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static async Task<IResult> GetShellLayoutAsync(ClaimsPrincipal user, ShellLayoutService layouts, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _) || !Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var layout = await layouts.GetAsync(accountId, profileId, cancellationToken);
        return Results.Ok(new ShellLayoutDto(layout.Bar, layout.Rail));
    }

    private static async Task<IResult> SetShellLayoutAsync(ClaimsPrincipal user, ShellLayoutDto request, ShellLayoutService layouts, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _) || !Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var layout = new ShellLayout(request.Bar, request.Rail);
        if (!layout.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["layout"] = ["bar is top or bottom; rail is left or right."] });
        }

        return await layouts.SetAsync(accountId, profileId, layout, cancellationToken)
            ? Results.Ok(request)
            : ProblemResult.From(AuthErrors.InvalidToken);
    }

    private static async Task<IResult> GetSubtitleStyleAsync(ClaimsPrincipal user, SubtitleStyleService styles, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _) || !Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var look = await styles.GetAsync(accountId, profileId, cancellationToken);
        return Results.Ok(new SubtitleStyleDto(look.Size, look.Style));
    }

    private static async Task<IResult> SetSubtitleStyleAsync(ClaimsPrincipal user, SubtitleStyleDto request, SubtitleStyleService styles, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _) || !Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var look = new SubtitleStyle(request.Size, request.Style);
        if (!look.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["style"] = ["size is small, medium or large; style is shadow, box, contrast or inverse."] });
        }

        return await styles.SetAsync(accountId, profileId, look, cancellationToken)
            ? Results.Ok(request)
            : ProblemResult.From(AuthErrors.InvalidToken);
    }

    private static async Task<IResult> CreateProfileAsync(ClaimsPrincipal user, CreateProfileRequest request, CreateProfileHandler handler, IAccountQueries queries, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var created = await handler.HandleAsync(accountId, request, cancellationToken);
        if (created.IsFailure)
        {
            return ProblemResult.From(created.Error);
        }

        var profile = (await queries.GetByIdAsync(accountId, cancellationToken))?.Profiles.FirstOrDefault(each => each.Id == created.Value);
        return Results.Created($"{ApiEndpoints.V1Prefix}/accounts/me/profiles/{created.Value}", profile);
    }

    private static async Task<IResult> UpdateProfileAsync(Guid id, ClaimsPrincipal user, UpdateProfileRequest request, UpdateProfileHandler handler, IAccountQueries queries, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var updated = await handler.HandleAsync(accountId, id, request, cancellationToken);
        return updated.IsFailure
            ? ProblemResult.From(updated.Error)
            : Results.Ok((await queries.GetByIdAsync(accountId, cancellationToken))?.Profiles.FirstOrDefault(each => each.Id == id));
    }

    private static async Task<IResult> DeleteProfileAsync(Guid id, ClaimsPrincipal user, DeleteProfileHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.HandleAsync(accountId, id, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> SetPinAsync(Guid id, ClaimsPrincipal user, SetProfilePinRequest request, SetProfilePinHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.HandleAsync(accountId, id, request.Pin, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> SetFirstPinAsync(Guid id, ClaimsPrincipal user, SetProfilePinRequest request, SetFirstProfilePinHandler handler, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        Guid? callerProfileId = Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out var held) ? held : null;
        var isAdmin = user.FindFirstValue(StratosClaims.Role) is "serverAdmin" or "accountAdmin";
        return (await handler.HandleAsync(accountId, id, request.Pin, callerProfileId, isAdmin, cancellationToken)).ToHttpResult();
    }

    private static async Task<IResult> UnlockPinAsync(Guid id, ClaimsPrincipal user, UnlockProfilePinRequest request, UnlockProfilePinHandler handler, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? (await handler.HandleAsync(accountId, id, request.Password, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> GetMeAsync(ClaimsPrincipal user, IAccountQueries accounts, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            || await accounts.GetByIdAsync(accountId, cancellationToken) is not { } account)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return Results.Ok(account);
    }
}
