// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Preferences;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Auth;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps the shell menu (CLI-UI-10): what the top bar and the side rail show. A profile reads the menu resolved for it and writes
/// its own; an account admin writes the account's default; the server admin, on the administration port, writes the server's default.
/// </summary>
internal static class ShellMenuEndpoints
{
    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapShellMenuEndpoints(this RouteGroupBuilder api)
    {
        var mine = api.MapGroup("/accounts/me/shell-menu").WithTags("Account").RequireAuthorization();
        mine.MapGet("/", GetMineAsync)
            .WithSummary("Get the profile's shell menu")
            .WithDescription("The top bar and rail entries that apply to the signed-in profile: its own, else the account's default, else the server's, else the factory default. Libraries that are gone or hidden from the profile are left out. Source says where the lists come from.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        mine.MapPut("/", SetMineAsync)
            .WithSummary("Set the profile's shell menu")
            .WithDescription("Stores the signed-in profile's own lists. Entries: home, search, libraries, collections, downloads, notifications, settings, library:{id}. One list per entry; home and settings are always present.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        mine.MapDelete("/", ResetMineAsync)
            .WithSummary("Reset the profile's shell menu")
            .WithDescription("Removes the profile's own lists, so the account's default applies again. Answers the menu that applies now.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var account = api.MapGroup("/accounts/me/shell-menu/default").WithTags("Account").RequireAuthorization(AuthPolicies.AccountAdmin);
        account.MapGet("/", GetAccountDefaultAsync)
            .WithSummary("Get the account's default shell menu")
            .WithDescription("What a profile of this account without its own lists shows: the account's default, else the server's, else the factory default.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        account.MapPut("/", SetAccountDefaultAsync)
            .WithSummary("Set the account's default shell menu")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        account.MapDelete("/", ResetAccountDefaultAsync)
            .WithSummary("Reset the account's default shell menu")
            .WithDescription("Removes the account's default, so the server's applies again.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        var server = api.MapGroup("/system/shell-menu").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        server.MapGet("/", GetServerDefaultAsync)
            .WithSummary("Get the server's default shell menu")
            .WithDescription("The default of every account without its own: the server's, else the factory default.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        server.MapPut("/", SetServerDefaultAsync)
            .WithSummary("Set the server's default shell menu")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        server.MapDelete("/", ResetServerDefaultAsync)
            .WithSummary("Reset the server's default shell menu")
            .WithDescription("Removes the server's default, so the factory default applies again.")
            .Produces<ShellMenuDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static ShellMenuDto ToDto(ResolvedShellMenu resolved) =>
        new(resolved.Menu.Top, resolved.Menu.Rail, resolved.Source switch
        {
            PreferenceScope.Profile => "profile",
            PreferenceScope.Account => "account",
            PreferenceScope.Server => "server",
            _ => "factory",
        });

    private static bool TryReadCaller(ClaimsPrincipal user, out Guid accountId, out Guid profileId)
    {
        profileId = Guid.Empty;
        return AuthEndpoints.TryReadSignIn(user, out accountId, out _) && Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
    }

    private static async Task<IResult> GetMineAsync(ClaimsPrincipal user, ShellMenuService menus, CancellationToken cancellationToken) =>
        TryReadCaller(user, out var accountId, out var profileId)
            ? Results.Ok(ToDto(await menus.GetAsync(accountId, profileId, cancellationToken)))
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> SetMineAsync(ClaimsPrincipal user, ShellMenuDto request, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!TryReadCaller(user, out var accountId, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var stored = await menus.SetAsync(PreferenceScope.Profile, accountId, profileId, new ShellMenu(request.Top ?? [], request.Rail ?? []), cancellationToken);
        return stored.IsFailure
            ? ProblemResult.From(stored.Error)
            : Results.Ok(ToDto(await menus.GetAsync(accountId, profileId, cancellationToken)));
    }

    private static async Task<IResult> ResetMineAsync(ClaimsPrincipal user, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!TryReadCaller(user, out var accountId, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        await menus.ResetAsync(PreferenceScope.Profile, accountId, profileId, cancellationToken);
        return Results.Ok(ToDto(await menus.GetAsync(accountId, profileId, cancellationToken)));
    }

    private static async Task<IResult> GetAccountDefaultAsync(ClaimsPrincipal user, ShellMenuService menus, CancellationToken cancellationToken) =>
        AuthEndpoints.TryReadSignIn(user, out var accountId, out _)
            ? Results.Ok(ToDto(await menus.GetDefaultAsync(accountId, cancellationToken)))
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> SetAccountDefaultAsync(ClaimsPrincipal user, ShellMenuDto request, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!TryReadCaller(user, out var accountId, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var stored = await menus.SetAsync(PreferenceScope.Account, accountId, profileId, new ShellMenu(request.Top ?? [], request.Rail ?? []), cancellationToken);
        return stored.IsFailure
            ? ProblemResult.From(stored.Error)
            : Results.Ok(ToDto(await menus.GetDefaultAsync(accountId, cancellationToken)));
    }

    private static async Task<IResult> ResetAccountDefaultAsync(ClaimsPrincipal user, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        await menus.ResetAsync(PreferenceScope.Account, accountId, null, cancellationToken);
        return Results.Ok(ToDto(await menus.GetDefaultAsync(accountId, cancellationToken)));
    }

    private static async Task<IResult> GetServerDefaultAsync(ShellMenuService menus, CancellationToken cancellationToken) =>
        Results.Ok(ToDto(await menus.GetServerDefaultAsync(cancellationToken)));

    private static async Task<IResult> SetServerDefaultAsync(ClaimsPrincipal user, ShellMenuDto request, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var stored = await menus.SetAsync(PreferenceScope.Server, accountId, null, new ShellMenu(request.Top ?? [], request.Rail ?? []), cancellationToken);
        return stored.IsFailure
            ? ProblemResult.From(stored.Error)
            : Results.Ok(ToDto(await menus.GetServerDefaultAsync(cancellationToken)));
    }

    private static async Task<IResult> ResetServerDefaultAsync(ClaimsPrincipal user, ShellMenuService menus, CancellationToken cancellationToken)
    {
        if (!AuthEndpoints.TryReadSignIn(user, out var accountId, out _))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        await menus.ResetAsync(PreferenceScope.Server, accountId, null, cancellationToken);
        return Results.Ok(ToDto(await menus.GetServerDefaultAsync(cancellationToken)));
    }
}
