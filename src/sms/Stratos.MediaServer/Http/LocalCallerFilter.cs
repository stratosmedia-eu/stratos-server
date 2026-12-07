// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.Http;

/// <summary>
/// Lets only callers on the server's own machine reach an endpoint, and answers everyone else with 403.
/// </summary>
/// <remarks>
/// A stand-in until the <c>ServerAdmin</c> policy exists (AUTH-05), for endpoints that would be dangerous
/// while the API has no sign-in at all. A request that came through a reverse proxy counts as remote, also
/// when the proxy runs on this machine (<see cref="RequestOrigin.IsLocalMachine"/>).
/// </remarks>
internal sealed class LocalCallerFilter : IEndpointFilter
{
    /// <summary>Tells whether a request was made on the server's own machine, not through a proxy.</summary>
    /// <param name="context">The request.</param>
    /// <returns>
    /// <c>true</c> for a loopback connection (or one without an address: in-process or a Unix socket) that came from
    /// no trusted proxy and carries no forwarding header.
    /// </returns>
    public static bool IsLocal(HttpContext context) => RequestOrigin.IsLocalMachine(context);

    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        return IsLocal(context.HttpContext)
            ? await next(context).ConfigureAwait(false)
            : ProblemResult.From(AuthErrors.Forbidden);
    }
}
