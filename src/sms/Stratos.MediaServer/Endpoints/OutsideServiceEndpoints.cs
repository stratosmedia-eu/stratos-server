// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.ServerInfo;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system/outside-services</c> (D-25): the outside services the server contacts, for server admins.</summary>
internal static class OutsideServiceEndpoints
{
    /// <summary>Maps the endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapOutsideServiceEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/system/outside-services", (OutsideServicesQuery query) => Results.Ok(query.Get()))
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("List the outside services")
            .WithDescription("Every outside service the server is set up to contact (metadata providers, the Orbit store, podcast feeds), whether it is switched on, and the host names it connects to. A service that is off or lacks its key is listed too. For server admins.")
            .Produces<IReadOnlyList<OutsideServiceDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }
}
