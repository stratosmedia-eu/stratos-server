// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Endpoints;

internal static partial class ItemEndpoints
{
    private static void MapItemSegments(this RouteGroupBuilder items) => items.MapGet("/{id:guid}/segments", SegmentsAsync)
        .RequireAuthorization(AuthPolicies.Viewer)
        .WithSummary("List playback segments")
        .WithDescription("The stored, displayable playback segments in milliseconds. Returns an empty list when no segment was detected or 404 when the item is missing or hidden.")
        .Produces<IReadOnlyList<ItemSegmentDto>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<IResult> SegmentsAsync(Guid id, ClaimsPrincipal user, ItemSegmentsQuery query, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var segments = await query.GetAsync(id, profileId, cancellationToken);
        return segments is null ? ProblemResult.From(MediaItemErrors.NotFound(id)) : Results.Ok<IReadOnlyList<ItemSegmentDto>>(segments);
    }
}
