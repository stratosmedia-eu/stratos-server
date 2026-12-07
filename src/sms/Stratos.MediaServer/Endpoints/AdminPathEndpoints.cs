// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.Extensions.Options;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system/admin-path</c> (SEC-08.4): the path the web admin is served at, for server admins on the administration port.</summary>
internal static class AdminPathEndpoints
{
    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapAdminPathEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/system/admin-path").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        group.MapGet("/", async (AdminPath path, CancellationToken cancellationToken) => Results.Ok(new AdminPathDto(await path.GetAsync(cancellationToken))))
            .WithSummary("Get the path of the web admin")
            .Produces<AdminPathDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapPut("/", SetAsync)
            .WithSummary("Choose the path of the web admin")
            .WithDescription("Letters, digits and dashes, at least 6 characters; common names such as admin or manage are refused. The old path answers 404 at once.")
            .Produces<AdminPathDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static async Task<IResult> SetAsync(
        SetAdminPathRequest request,
        ClaimsPrincipal user,
        AdminPath path,
        IOptions<AdminListenerOptions> options,
        IAuditWriter audit,
        CancellationToken cancellationToken)
    {
        var valid = path.Check(request.Path, options.Value.RefusedPaths);
        if (valid.IsFailure)
        {
            return ProblemResult.From(valid.Error);
        }

        await path.SetAsync(valid.Value, cancellationToken);
        await audit.WriteAsync(
            AuditTrail.Basic,
            AuditEventTypes.SettingChanged,
            AuditResult.Success,
            AuditActorKind.User,
            new AuditWriteOptions
            {
                ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                SubjectType = "setting",
                DetailsJson = $$"""{"key":"{{AdminPath.Key}}"}""",
            },
            cancellationToken);
        return Results.Ok(new AdminPathDto(valid.Value));
    }
}
