// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// Answers 404 to every request on the administration port from outside the home network, before any other
/// middleware can answer (DECISIONS.md D-37: the second check behind the private-address binding). With
/// <see cref="AdminListenerOptions.AllowRemote"/> such a request goes on to <see cref="RemoteAdminCheck"/>, which
/// applies the other two locks once the caller is known.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="options">The administration options, for the port.</param>
internal sealed class AdminListenerGate(RequestDelegate next, IOptions<AdminListenerOptions> options)
{
    /// <summary>Lets the request through, or ends it with an empty 404.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the request is handled.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var admin = options.Value;
        if (context.Connection.LocalPort == admin.HttpPort && !admin.AllowRemote && !IsHomeNetwork(RequestOrigin.GetCaller(context), admin))
        {
            return Stratos.MediaServer.Security.PlainNotFound.WriteAsync(context);
        }

        return next(context);
    }

    /// <summary>
    /// Tells whether a caller counts as the home network on the administration port: the media port's rule, minus the
    /// CGNAT VPN ranges (Tailscale's IPv4 and IPv6) unless <see cref="AdminListenerOptions.TrustCgnatVpn"/> is on.
    /// </summary>
    /// <param name="caller">The caller, after the trusted proxies.</param>
    /// <param name="admin">The administration options.</param>
    /// <returns><c>true</c> for a caller on the home network.</returns>
    public static bool IsHomeNetwork(CallerOrigin caller, AdminListenerOptions admin) =>
        caller.IsLocalNetwork
        && (admin.TrustCgnatVpn || caller.Address is null || !IPAddress.TryParse(caller.Address, out var address) || !AdminListenerAddresses.IsCgnat(address));
}
