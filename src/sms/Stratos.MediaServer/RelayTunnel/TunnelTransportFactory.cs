// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// Kestrel's transport for IP endpoints while the relay connector is on: the normal socket transport, each listener
/// wrapped in a <see cref="TunnelListener"/>. Registered after Kestrel's own factory, so Kestrel asks it first; it takes
/// IP endpoints only and leaves Unix sockets and handles to the default.
/// </summary>
/// <param name="socketOptions">The socket transport's options.</param>
/// <param name="loggerFactory">The logger factory of the socket transport.</param>
/// <param name="dispatcher">Where the wrapped listeners take their tunnels from.</param>
internal sealed class TunnelTransportFactory(IOptions<SocketTransportOptions> socketOptions, ILoggerFactory loggerFactory, TunnelDispatcher dispatcher)
    : IConnectionListenerFactory, IConnectionListenerFactorySelector
{
    private readonly SocketTransportFactory _sockets = new(socketOptions, loggerFactory);

    /// <inheritdoc/>
    public bool CanBind(EndPoint endpoint) => endpoint is IPEndPoint;

    /// <inheritdoc/>
    public async ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default)
    {
        var inner = await _sockets.BindAsync(endpoint, cancellationToken).ConfigureAwait(false);
        return new TunnelListener(inner, dispatcher);
    }
}
