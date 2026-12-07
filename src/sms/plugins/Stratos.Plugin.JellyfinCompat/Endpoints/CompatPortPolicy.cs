// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Options;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Keeps the Jellyfin-compatible API and everything else on separate ports (DECISIONS.md D-04): on the compat
/// port only compat routes can match, and on every other port they cannot.
/// </summary>
/// <remarks>
/// The port is the one the connection arrived on, not the one in the <c>Host</c> header, so the rule holds
/// behind a reverse proxy and a container's port mapping.
/// </remarks>
/// <param name="options">The plugin options, for the compat port.</param>
internal sealed class CompatPortPolicy(IOptions<JellyfinCompatOptions> options) : MatcherPolicy, IEndpointSelectorPolicy
{
    /// <summary>Gets the position among the matcher policies: before the framework's own, so a route on the wrong port is gone before methods are compared.</summary>
    public override int Order => -2000;

    /// <inheritdoc/>
    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => true;

    /// <inheritdoc/>
    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(candidates);

        var onCompatPort = httpContext.Connection.LocalPort == options.Value.HttpPort;
        for (var i = 0; i < candidates.Count; i++)
        {
            var isCompatRoute = candidates[i].Endpoint?.Metadata.GetMetadata<CompatRouteMetadata>() is not null;
            if (candidates.IsValidCandidate(i) && isCompatRoute != onCompatPort)
            {
                candidates.SetValidity(i, false);
            }
        }

        return Task.CompletedTask;
    }
}
