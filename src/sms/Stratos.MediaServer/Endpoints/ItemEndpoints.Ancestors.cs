// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Http;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Endpoints;

internal static partial class ItemEndpoints
{
    private static async Task<IResult> GetAncestorsAsync(
        Guid id, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var ancestors = await ItemAncestorsQuery.GetAsync(queries, id, profileId, cancellationToken);
        if (ancestors is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var summaries = ancestors.Parents.Select(parent => new ItemAncestorDto(parent.Id, parent.Title, parent.MediaType, parent.Kind.Value)).ToList();
        if (ancestors.Library is { } library)
        {
            summaries.Add(new ItemAncestorDto(library.Id, library.Name, library.MediaType));
        }

        return Results.Ok<IReadOnlyList<ItemAncestorDto>>(summaries);
    }
}
