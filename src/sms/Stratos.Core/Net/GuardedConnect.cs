// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Stratos.Core.Results;

namespace Stratos.Core.Net;

/// <summary>
/// The <see cref="SocketsHttpHandler.ConnectCallback"/> that checks an address against an
/// <see cref="OutboundAddressPolicy"/> and connects to the very address it checked.
/// </summary>
/// <remarks>
/// <para>
/// The host is resolved here, once per connection. The first allowed address is the one the socket
/// connects to; the host name is never resolved again, so an attacker's DNS server cannot answer with a
/// public address for the check and a private one for the connection (DNS rebinding). TLS and the
/// <c>Host</c> header still use the original host name, because the handler only gets the stream.
/// </para>
/// <para>A literal IP address in the URL goes through the same check, without a lookup.</para>
/// </remarks>
public sealed class GuardedConnect
{
    private readonly OutboundAddressPolicy _policy;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolver;
    private readonly Func<IPEndPoint, CancellationToken, ValueTask<Stream>> _connector;

    /// <summary>Creates the callback.</summary>
    /// <param name="policy">Which addresses may be connected to.</param>
    /// <param name="resolver">Looks up a host name. <c>null</c> uses DNS; tests pass their own.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="policy"/> is <c>null</c>.</exception>
    public GuardedConnect(
        OutboundAddressPolicy policy,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
        : this(policy, resolver, connector: null)
    {
    }

    /// <summary>Creates the callback with a replaceable socket step, so that tests can watch which address is used.</summary>
    /// <param name="policy">Which addresses may be connected to.</param>
    /// <param name="resolver">Looks up a host name, or <c>null</c> for DNS.</param>
    /// <param name="connector">Opens the stream to an address, or <c>null</c> for a TCP socket.</param>
    internal GuardedConnect(
        OutboundAddressPolicy policy,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver,
        Func<IPEndPoint, CancellationToken, ValueTask<Stream>>? connector)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _policy = policy;
        _resolver = resolver ?? Dns.GetHostAddressesAsync;
        _connector = connector ?? ConnectSocketAsync;
    }

    /// <summary>Resolves a host and picks the address to connect to.</summary>
    /// <param name="host">A host name or a literal IP address.</param>
    /// <param name="cancellationToken">Token to cancel the lookup.</param>
    /// <returns>The first allowed address (IPv4 before IPv6), or <see cref="NetErrors.AddressBlocked"/> when there is none.</returns>
    /// <exception cref="SocketException">Thrown when the host does not resolve to any address.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<IPAddress>> ResolveAllowedAsync(string host, CancellationToken cancellationToken = default)
    {
        var allowed = await ResolveAllAllowedAsync(host, cancellationToken).ConfigureAwait(false);
        return allowed.Count == 0 ? NetErrors.AddressBlocked : Result.Success(allowed[0]);
    }

    /// <summary>Resolves a host once and returns every address the policy allows, IPv4 before IPv6.</summary>
    /// <param name="host">A host name or a literal IP address.</param>
    /// <param name="cancellationToken">Token to cancel the lookup.</param>
    /// <returns>The allowed addresses in the order to try them; empty when the policy refuses all of them.</returns>
    /// <remarks>
    /// IPv4 comes first because a server without working IPv6 would otherwise wait for a dead address before
    /// reaching a live one. Every address in the list passed the policy, so trying them in turn needs no second
    /// lookup, which is what keeps DNS rebinding out.
    /// </remarks>
    /// <exception cref="SocketException">Thrown when the host does not resolve to any address.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    private async Task<IReadOnlyList<IPAddress>> ResolveAllAllowedAsync(string host, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);

        IPAddress[] addresses;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
        {
            addresses = [literal];
        }
        else
        {
            addresses = await _resolver(host, cancellationToken).ConfigureAwait(false);
            if (addresses.Length == 0)
            {
                throw new SocketException((int)SocketError.HostNotFound);
            }
        }

        return
        [
            .. addresses.Where(address => address.AddressFamily == AddressFamily.InterNetwork && _policy.IsAllowed(address)),
            .. addresses.Where(address => address.AddressFamily != AddressFamily.InterNetwork && _policy.IsAllowed(address)),
        ];
    }

    /// <summary>Opens the connection for a request. Pass this method as the handler's <see cref="SocketsHttpHandler.ConnectCallback"/>.</summary>
    /// <param name="context">The host and port the handler wants to reach.</param>
    /// <param name="cancellationToken">Token to cancel the connection attempt.</param>
    /// <returns>The connected stream.</returns>
    /// <exception cref="OutboundAddressBlockedException">Thrown when no address of the host is allowed.</exception>
    /// <exception cref="SocketException">Thrown when every allowed address refused the connection.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var allowed = await ResolveAllAllowedAsync(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
        if (allowed.Count == 0)
        {
            throw new OutboundAddressBlockedException();
        }

        SocketException? last = null;
        foreach (var address in allowed)
        {
            try
            {
                return await _connector(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException exception)
            {
                last = exception;
            }
        }

        throw last!;
    }

    private static async ValueTask<Stream> ConnectSocketAsync(IPEndPoint endPoint, CancellationToken cancellationToken)
    {
        var socket = new Socket(endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(endPoint, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
