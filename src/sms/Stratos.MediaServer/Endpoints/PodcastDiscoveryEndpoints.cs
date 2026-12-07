// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Podcasts.Discovery;
using Stratos.Sdk.Podcasts;

namespace Stratos.MediaServer.Endpoints;

internal static class PodcastDiscoveryEndpoints
{
    /// <summary>Maps directory discovery on the media API, only while the Podcasts plugin is on.</summary>
    /// <param name="api">The versioned API group.</param>
    public static void MapPodcastDiscoveryEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/podcasts/discovery/search", async (PodcastDiscoveryRequest request, PodcastDiscoveryService service, CancellationToken cancellationToken) =>
        {
            var result = await service.SearchAsync(request, cancellationToken);
            return result.IsSuccess ? Results.Ok(result.Value) : (IResult)ProblemResult.From(result.Error);
        }).RequireAuthorization(AuthPolicies.Viewer)
            .WithTags("Podcasts")
            .WithSummary("Search the admin-enabled podcast directory")
            .WithDescription("Sends the query and server IP to Apple Podcasts. Off until enabled in Plugins:podcasts:Discovery. This does not subscribe, download or fetch artwork.")
            .Produces<PodcastDiscoveryResponse>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(422).ProducesProblem(429).ProducesProblem(500);
    }
}
