// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.Extensions.Options;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system/remote-admin</c> (D-37): the admin app's switch for remote administration, for server admins.</summary>
internal static class RemoteAdminEndpoints
{
    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapRemoteAdminEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/system/remote-admin").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        group.MapGet("/", GetAsync)
            .WithSummary("Get the remote administration switch")
            .WithDescription("Whether the admin app's switch for remote administration is on, and whether the server's configuration allows remote administration at all. A remote request also needs a second factor in its sign-in.")
            .Produces<RemoteAdminDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapPut("/", SetAsync)
            .WithSummary("Switch remote administration")
            .WithDescription("Turns the admin app's lock of remote administration on or off. The configuration lock (Stratos:Admin:AllowRemote) is not changed by any API.")
            .Produces<RemoteAdminDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static async Task<IResult> GetAsync(RemoteAdminSwitch remoteSwitch, IOptions<AdminListenerOptions> options, CancellationToken cancellationToken) =>
        Results.Ok(new RemoteAdminDto(await remoteSwitch.IsOnAsync(cancellationToken), options.Value.AllowRemote));

    private static async Task<IResult> SetAsync(
        SetRemoteAdminRequest request,
        ClaimsPrincipal user,
        RemoteAdminSwitch remoteSwitch,
        IOptions<AdminListenerOptions> options,
        IAuditWriter audit,
        CancellationToken cancellationToken)
    {
        await remoteSwitch.SetAsync(request.Enabled, cancellationToken);
        await audit.WriteAsync(
            AuditTrail.Basic,
            AuditEventTypes.SettingChanged,
            AuditResult.Success,
            AuditActorKind.User,
            new AuditWriteOptions
            {
                ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                SubjectType = "setting",
                DetailsJson = $$"""{"key":"{{RemoteAdminSwitch.Key}}","value":{{(request.Enabled ? "true" : "false")}}}""",
            },
            cancellationToken);
        return Results.Ok(new RemoteAdminDto(request.Enabled, options.Value.AllowRemote));
    }
}
