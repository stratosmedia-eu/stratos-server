// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Network;

/// <summary>
/// Takes the client's address, scheme and host name from the forwarding headers of a trusted proxy (NET1-01), and
/// ignores those headers from everyone else.
/// </summary>
/// <remarks>
/// <para>
/// Only a connection from an address in <see cref="NetworkOptions.TrustedProxies"/> is read, and only the header
/// kind in <see cref="NetworkOptions.ForwardedHeader"/>. The <c>for</c> list is walked from the nearest hop back:
/// the first address that is not a trusted proxy is the client, so a value the client wrote itself further left
/// never counts. An entry without an address ends the walk at the last proxy that was trusted.
/// </para>
/// <para>
/// After it, <c>Connection.RemoteIpAddress</c> is the client's (the rate limits and sign-in records use it),
/// <c>Request.Scheme</c> and <c>Request.Host</c> are what the client called (the reported addresses use them),
/// and the request carries a <see cref="ProxiedRequestFeature"/>. The local port stays: the compat port policy
/// depends on it.
/// </para>
/// </remarks>
internal sealed class TrustedProxyMiddleware
{
    private const int MaxHostLength = 255;
    private readonly RequestDelegate _next;
    private readonly TrustedProxies _proxies;
    private readonly ForwardedHeader _header;

    /// <summary>Initializes a new instance of the <see cref="TrustedProxyMiddleware"/> class.</summary>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="options">The network options; validated at start-up.</param>
    public TrustedProxyMiddleware(RequestDelegate next, IOptions<NetworkOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _next = next;
        _proxies = new TrustedProxies(options.Value.TrustedProxies);
        _header = options.Value.ForwardedHeader;
    }

    /// <summary>Applies the forwarding headers when the connection comes from a trusted proxy, then calls the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The rest of the pipeline.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var peer = context.Connection.RemoteIpAddress;
        // A relay tunnel is never a proxy, whatever the list says (TUNNEL.md section 7).
        if (peer is not null && !_proxies.IsEmpty && _proxies.Contains(peer) && context.Features.Get<RelayTunnel.TunnelConnectionFeature>() is null)
        {
            Apply(context, peer);
        }

        // Once per request, for the use cases and the plugins, which cannot read the host's classification (NET1-04).
        context.Features.Set(RequestOrigin.Describe(context));
        return _next(context);
    }

    /// <summary>Finds the client in a list of hops: the nearest address, from the right, that is not a trusted proxy.</summary>
    /// <param name="hops">The <c>for</c> entries in header order.</param>
    /// <param name="peer">The trusted proxy the connection came from.</param>
    /// <param name="proxies">The trusted proxies.</param>
    /// <returns>
    /// The client's address, the last trusted address when the list ends or holds an entry without an address, or the
    /// peer when the list gives none; and whether that is a client. It is when the walk stopped at an address that is no
    /// trusted proxy, or took every entry of the list (a client on the proxy's own machine has the proxy's address, so
    /// "differs from the peer" is not the test, SEC-R4 M3). It is not when the walk stopped at an entry without an
    /// address, such as a malformed <c>Forwarded</c> line or <c>unknown</c>: the client is then not known, even if a
    /// trusted proxy was passed on the way.
    /// </returns>
    public static (IPAddress Client, bool Found) FindClient(IReadOnlyList<IPAddress?> hops, IPAddress peer, TrustedProxies proxies)
    {
        ArgumentNullException.ThrowIfNull(hops);
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(proxies);

        var current = peer;
        var found = false;
        for (var i = hops.Count - 1; i >= 0; i--)
        {
            if (hops[i] is not { } hop)
            {
                found = false;
                break;
            }

            current = hop;
            found = true;
            if (!proxies.Contains(hop))
            {
                break;
            }
        }

        return (LocalNetworks.Normalize(current), found);
    }

    private void Apply(HttpContext context, IPAddress peer)
    {
        var request = context.Request;
        var values = _header == ForwardedHeader.Forwarded
            ? ForwardedHeaderParser.FromForwarded(request.Headers)
            : ForwardedHeaderParser.FromXForwarded(request.Headers);

        var (client, found) = FindClient(values.For, peer, _proxies);
        context.Features.Set(new ProxiedRequestFeature(peer, found));
        if (found)
        {
            context.Connection.RemoteIpAddress = client;
            context.Connection.RemotePort = 0;
        }

        if (values.Proto is { } proto
            && (proto.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) || proto.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            request.Scheme = proto.ToLowerInvariant();
        }

        if (values.Host is { } host && IsHost(host))
        {
            request.Host = new HostString(host);
        }
    }

    /// <summary>Accepts a host name or address with an optional port, nothing else (no user, path, or spaces).</summary>
    private static bool IsHost(string value) =>
        value.Length <= MaxHostLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or ':' or '[' or ']')
        && Uri.TryCreate($"http://{value}/", UriKind.Absolute, out var uri)
        && uri.AbsolutePath == "/"
        && uri.Authority.Equals(value, StringComparison.OrdinalIgnoreCase);
}
