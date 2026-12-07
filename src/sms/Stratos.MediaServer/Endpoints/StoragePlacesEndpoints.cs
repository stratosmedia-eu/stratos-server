// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage.Queries;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Endpoints;

/// <summary>The storage places list (LIB-10): every library root, grouped by the place it is in, with its health and space.</summary>
internal static class StoragePlacesEndpoints
{
    /// <summary>Maps the storage places endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapStoragePlacesEndpoints(this RouteGroupBuilder api)
    {
        var storage = api.MapGroup("/storage").WithTags("Storage");

        storage.MapGet("/places", ListAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("List the storage places")
            .WithDescription("Every library root, grouped by the folder or share it is in, with its online state, last scan and free and total space. Space is omitted where the storage cannot say.")
            .Produces<IReadOnlyList<StoragePlaceDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> ListAsync(StoragePlacesHandler places, CancellationToken cancellationToken) =>
        Results.Ok(await places.ListAsync(cancellationToken));
}
