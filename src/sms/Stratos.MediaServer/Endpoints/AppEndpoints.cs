// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Apps;
using Stratos.Core.Auth;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Apps;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/apps</c>: the Apps section (APPS-01). Only when <see cref="Configuration.AppsOptions.Enabled"/>.</summary>
internal static class AppEndpoints
{
    /// <summary>Maps the app endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapAppEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/apps", ListAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<IReadOnlyList<AppDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithTags("Apps")
            .WithSummary("List the apps of the Apps section")
            .WithDescription("The installed apps the signed-in account may use, those of the official store first, each with the store it came from. Nothing is run by the server; empty until apps are installed through Orbit.");
        return api;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, IAppQueries queries, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId)
            ? Results.Ok(await queries.ListForAccountAsync(accountId, cancellationToken))
            : ProblemResult.From(AuthErrors.InvalidToken);
}
