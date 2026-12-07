// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Core.Net;

namespace Stratos.MediaServer.Network;

/// <summary>
/// Where a request comes from: the server's own machine, the home network, or elsewhere. The one place that
/// answers it, for the rate limits, the first-run setup, and the addresses the server reports (NET1-01).
/// </summary>
/// <remarks>
/// Runs after <see cref="TrustedProxyMiddleware"/>, so the client address is the real client's behind a trusted
/// proxy. A request with a forwarding header from a peer that is not a trusted proxy is treated as coming from
/// an unknown place: never the local machine, never the home network. So is a request that came through a relay
/// tunnel, whatever address the tunnel shows.
/// </remarks>
internal static class RequestOrigin
{
    /// <summary>Gets the client's address: the real client's behind a trusted proxy, otherwise the connection's.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The address, IPv4-mapped addresses as IPv4; <c>null</c> for an in-process or Unix-socket connection.</returns>
    public static IPAddress? GetClientAddress(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Connection.RemoteIpAddress is { } address ? LocalNetworks.Normalize(address) : null;
    }

    /// <summary>Tells whether the request came through a proxy: a trusted one, or any peer that sent a forwarding header.</summary>
    /// <param name="context">The request.</param>
    /// <returns><c>true</c> when a proxy is involved.</returns>
    public static bool IsThroughProxy(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Features.Get<ProxiedRequestFeature>() is not null || HasUntrustedForwarding(context);
    }

    /// <summary>
    /// Tells whether the request was made on the server's own machine: a loopback connection (or one without an
    /// address) that did not come through a proxy. A request from a trusted proxy is never local, even when the
    /// proxy runs on this machine.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><c>true</c> for a caller on this machine.</returns>
    public static bool IsLocalMachine(HttpContext context)
    {
        // A relay tunnel is remote whatever its address says (TUNNEL.md section 7, SEC-AUDIT-POC L1).
        if (IsTunnelled(context) || IsThroughProxy(context))
        {
            return false;
        }

        var address = GetClientAddress(context);
        return address is null || IPAddress.IsLoopback(address);
    }

    /// <summary>
    /// Tells whether the request comes from the home network: the local machine, or a client with a private,
    /// link-local, shared (CGNAT, Tailscale) or unique-local address. Behind a trusted proxy the client's own
    /// address decides; when the proxy named no client, the caller is unknown and not on the home network.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><c>true</c> for a caller on the home network; <c>false</c> for a remote or unknown one.</returns>
    public static bool IsLocalNetwork(HttpContext context)
    {
        if (IsTunnelled(context))
        {
            return false;
        }

        if (IsLocalMachine(context))
        {
            return true;
        }

        if (HasUntrustedForwarding(context) || context.Features.Get<ProxiedRequestFeature>() is { ClientFound: false })
        {
            return false;
        }

        return GetClientAddress(context) is { } address && LocalNetworks.Contains(address);
    }

    /// <summary>
    /// Gets the request's <see cref="CallerOrigin"/> for the use cases: the one <see cref="TrustedProxyMiddleware"/> stored,
    /// or, for a request it has not seen, one worked out now.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The client's address and whether it is on the home network.</returns>
    public static CallerOrigin GetCaller(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Features.Get<CallerOrigin>() ?? Describe(context);
    }

    /// <summary>Works out the request's <see cref="CallerOrigin"/>.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The client's address and whether it is on the home network.</returns>
    internal static CallerOrigin Describe(HttpContext context) =>
        new(GetClientAddress(context)?.ToString(), IsLocalNetwork(context));

    private static bool IsTunnelled(HttpContext context) =>
        context.Features.Get<RelayTunnel.TunnelConnectionFeature>() is not null;

    private static bool HasUntrustedForwarding(HttpContext context) =>
        context.Features.Get<ProxiedRequestFeature>() is null
        && (context.Request.Headers.ContainsKey(ForwardedHeaderParser.XForwardedForHeaderName)
            || context.Request.Headers.ContainsKey(ForwardedHeaderParser.ForwardedHeaderName));
}
