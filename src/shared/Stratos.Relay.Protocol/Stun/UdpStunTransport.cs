// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>
/// <see cref="IStunTransport"/> over one UDP socket. Several requests may wait at once (a NAT check asks two relays
/// together); answers are matched by transaction ID and by the server they came from, anything else is dropped.
/// </summary>
public sealed class UdpStunTransport : IStunTransport, IDisposable
{
    private readonly Socket _socket;
    private readonly ConcurrentDictionary<string, (IPEndPoint Server, TaskCompletionSource<byte[]> Answer)> _pending = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private Task? _receiving;

    /// <summary>Opens the socket.</summary>
    /// <param name="localEndPoint">
    /// Where to bind; <c>null</c> means any address and a free port, on a dual-stack socket where the system has IPv6.
    /// </param>
    /// <exception cref="SocketException">Thrown when the socket cannot be bound.</exception>
    public UdpStunTransport(IPEndPoint? localEndPoint = null)
    {
        var dualStack = localEndPoint is null && Socket.OSSupportsIPv6;
        var bindTo = localEndPoint ?? new IPEndPoint(dualStack ? IPAddress.IPv6Any : IPAddress.Any, 0);
        _socket = new Socket(bindTo.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        if (dualStack)
        {
            _socket.DualMode = true;
        }

        _socket.Bind(bindTo);
    }

    /// <summary>Gets the local endpoint of the socket.</summary>
    public IPEndPoint LocalEndPoint => (IPEndPoint)_socket.LocalEndPoint!;

    /// <inheritdoc/>
    public async ValueTask<byte[]?> ExchangeAsync(IPEndPoint server, ReadOnlyMemory<byte> request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        ObjectDisposedException.ThrowIf(_stop.IsCancellationRequested, this);
        if (request.Length < Stun.HeaderBytes)
        {
            throw new ArgumentException("The request is not a STUN message.", nameof(request));
        }

        var key = Convert.ToHexString(request.Span.Slice(8, Stun.TransactionIdBytes));
        var answer = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[key] = (Normalize(server), answer);
        EnsureReceiving();
        try
        {
            await _socket.SendToAsync(request, SocketFlags.None, server, cancellationToken).ConfigureAwait(false);
            return await answer.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (SocketException)
        {
            // Unreachable network or host: the same as no answer.
            return null;
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stop.Cancel();
        _socket.Dispose();
        _stop.Dispose();
    }

    private void EnsureReceiving()
    {
        lock (_gate)
        {
            _receiving ??= ReceiveAsync(_stop.Token);
        }
    }

    private async Task ReceiveAsync(CancellationToken stop)
    {
        var buffer = new byte[Stun.MaxDatagramBytes];
        EndPoint any = new IPEndPoint(_socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
        while (!stop.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try
            {
                result = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, any, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                // An ICMP error for an earlier send (Windows reports it here); the socket still works.
                continue;
            }

            if (result.ReceivedBytes < Stun.HeaderBytes || result.RemoteEndPoint is not IPEndPoint from)
            {
                continue;
            }

            var key = Convert.ToHexString(buffer.AsSpan(8, Stun.TransactionIdBytes));
            if (_pending.TryGetValue(key, out var pending) && pending.Server.Equals(Normalize(from)))
            {
                pending.Answer.TrySetResult(buffer.AsSpan(0, result.ReceivedBytes).ToArray());
            }
        }
    }

    private static IPEndPoint Normalize(IPEndPoint endPoint) =>
        endPoint.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(endPoint.Address.MapToIPv4(), endPoint.Port) : endPoint;
}
