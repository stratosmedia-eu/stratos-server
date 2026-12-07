// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// Keeps the administration and everything else on separate ports (DECISIONS.md D-37): on the administration port
/// only administration routes can match; on every other port they cannot.
/// </summary>
/// <remarks>
/// The port is the one the connection arrived on, not the one in the <c>Host</c> header. A route that cannot match
/// answers 404, so nothing shows that an administration exists. Who the caller is does not matter here: routing runs
/// before the trusted-proxy middleware has found the real client, so <see cref="AdminListenerGate"/> (and, for remote
/// administration, <see cref="RemoteAdminCheck"/>) checks the
/// caller's network after it.
/// </remarks>
/// <param name="options">The administration options, for the port.</param>
internal sealed class AdminListenerPolicy(IOptions<AdminListenerOptions> options) : MatcherPolicy, IEndpointSelectorPolicy
{
    /// <summary>Gets the position among the matcher policies: next to the compat port policy, before the framework's own.</summary>
    public override int Order => -1999;

    /// <inheritdoc/>
    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => true;

    /// <inheritdoc/>
    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(candidates);

        var onAdminPort = httpContext.Connection.LocalPort == options.Value.HttpPort;
        for (var i = 0; i < candidates.Count; i++)
        {
            var isAdminRoute = candidates[i].Endpoint?.Metadata.GetMetadata<AdminRouteMetadata>() is not null;
            if (candidates.IsValidCandidate(i) && isAdminRoute != onAdminPort)
            {
                candidates.SetValidity(i, false);
            }
        }

        return Task.CompletedTask;
    }
}
