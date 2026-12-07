// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// The rules for a request that came through a relay tunnel (<c>TUNNEL.md</c> section 7), before anything else looks at
/// it: the caller is remote whatever any header says; forwarded headers are dropped (a tunnel is never a trusted proxy);
/// and a <c>Host</c> other than the device's loopback (<c>localhost</c>, <c>127.0.0.1</c>, <c>[::1]</c>, any port) gets
/// <c>400</c>, so a web page that points a browser on the device at the connect helper under its own name (DNS
/// rebinding) cannot use the device's tunnel.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
internal sealed class TunnelRequestMiddleware(RequestDelegate next)
{
    private static readonly string[] _forwardedHeaders = ["Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Forwarded-Prefix", "X-Real-IP"];

    /// <summary>Applies the tunnel's rules to a tunnelled request; other requests pass unchanged.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the request is handled.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Features.Get<TunnelConnectionFeature>() is null)
        {
            return next(context);
        }

        if (!IsLoopbackHost(context.Request.Host.Host))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "text/plain";
            return context.Response.WriteAsync("Bad Request");
        }

        foreach (var header in _forwardedHeaders)
        {
            context.Request.Headers.Remove(header);
        }

        context.Features.Set(new CallerOrigin(context.Connection.RemoteIpAddress?.ToString(), IsLocalNetwork: false));
        return next(context);
    }

    /// <summary>Gets whether a host name (without port) is the device's own loopback.</summary>
    /// <param name="host">The host from the request's <c>Host</c> header.</param>
    /// <returns><c>true</c> for <c>localhost</c>, <c>127.0.0.1</c> and <c>[::1]</c>.</returns>
    internal static bool IsLoopbackHost(string? host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "[::1]", StringComparison.Ordinal);
}
