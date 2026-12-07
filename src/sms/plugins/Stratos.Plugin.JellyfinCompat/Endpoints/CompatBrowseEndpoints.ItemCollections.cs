// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Stratos.Plugin.JellyfinCompat.Browsing;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

internal static partial class CompatBrowseEndpoints
{
    private static Task<IResult> GetItemCollectionsAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user, CollectionBrowser collections, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        if (BrowseRequest.Guid(request.Query, "UserId") is { } requestedProfile && requestedProfile != Guid.Empty && requestedProfile != profile)
        {
            return Task.FromResult(Results.NotFound());
        }

        return collections.ListContainingItemAsync(itemId, profile, request.Query, cancellationToken);
    }
}
