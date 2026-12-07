// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Plugins;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/plugins</c>: the plugins of this server.</summary>
internal static class PluginEndpoints
{
    /// <summary>Maps the plugin endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapPluginEndpoints(this RouteGroupBuilder api)
    {
        var plugins = api.MapGroup("/plugins");

        // For server admins. The ServerAdmin policy is attached when it exists (AUTH-05), like the rest of /api/v1.
        plugins.MapGet("/", (PluginListQuery query) => Results.Ok(query.Get()))
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<IReadOnlyList<PluginDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithTags("Plugins")
            .WithSummary("List plugins")
            .WithDescription("Lists the plugins of this server. For server admins.");
        return api;
    }
}
