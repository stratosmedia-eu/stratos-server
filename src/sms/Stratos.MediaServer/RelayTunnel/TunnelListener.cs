// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Threading.Channels;
using Microsoft.AspNetCore.Connections;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// One of the server's own TCP listeners with a side door for tunnels: it hands Kestrel the socket connections of the
/// listener it wraps and the tunnel connections the <see cref="TunnelDispatcher"/> offers it, so a tunnel is served with
/// the endpoint's own settings and routes. (A Kestrel endpoint of its own would need <c>Listen</c> in code, which makes
/// Kestrel ignore the server's <c>urls</c>.)
/// </summary>
internal sealed class TunnelListener : IConnectionListener
{
    private readonly IConnectionListener _inner;
    private readonly TunnelDispatcher _dispatcher;
    private readonly Channel<ConnectionContext> _accepted = Channel.CreateUnbounded<ConnectionContext>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _pump;

    /// <summary>Wraps a bound listener and offers it to the dispatcher.</summary>
    /// <param name="inner">The socket listener.</param>
    /// <param name="dispatcher">Where tunnels come from.</param>
    public TunnelListener(IConnectionListener inner, TunnelDispatcher dispatcher)
    {
        _inner = inner;
        _dispatcher = dispatcher;
        _pump = PumpAsync();
        dispatcher.Add(this);
    }

    /// <inheritdoc/>
    public EndPoint EndPoint => _inner.EndPoint;

    /// <summary>Gets the port the listener is bound to, or 0 when it is not an IP endpoint.</summary>
    public int Port => _inner.EndPoint is IPEndPoint ip ? ip.Port : 0;

    /// <summary>Queues a tunnel connection for Kestrel.</summary>
    /// <param name="connection">The connection.</param>
    /// <returns><c>false</c> when the listener stopped accepting.</returns>
    public bool TryOffer(TunnelConnection connection) => _accepted.Writer.TryWrite(connection);

    /// <inheritdoc/>
    public async ValueTask<ConnectionContext?> AcceptAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _accepted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public ValueTask UnbindAsync(CancellationToken cancellationToken = default)
    {
        _dispatcher.Remove(this);
        return _inner.UnbindAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _dispatcher.Remove(this);
        await _inner.DisposeAsync().ConfigureAwait(false);
        await _pump.ConfigureAwait(false);
        while (_accepted.Reader.TryRead(out var left))
        {
            await left.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            // The socket listener returns null once it is unbound or disposed.
            while (await _inner.AcceptAsync().ConfigureAwait(false) is { } connection)
            {
                if (!_accepted.Writer.TryWrite(connection))
                {
                    await connection.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // Disposed while accepting: the server stops.
        }
        finally
        {
            _dispatcher.Remove(this);
            _accepted.Writer.TryComplete();
        }
    }
}
