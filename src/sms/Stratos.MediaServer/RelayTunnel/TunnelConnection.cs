// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Pipelines;
using System.Net;
using System.Net.Security;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using JoinedTunnel = Stratos.Relay.Protocol.Tunnel.RelayTunnel;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// One tunnelled connection as Kestrel sees it (<c>TUNNEL.md</c> section 7): the decrypted stream of the tunnel's TLS,
/// with the tunnel's own addresses. Disposing it first lets the response drain into the TLS, then ends the TLS with
/// <c>close_notify</c>, closes the tunnel and frees its slot. A tunnel that dropped ends the connection once, with one log line.
/// </summary>
internal sealed partial class TunnelConnection : ConnectionContext,
    IConnectionIdFeature, IConnectionTransportFeature, IConnectionItemsFeature, IConnectionLifetimeFeature, IConnectionEndPointFeature
{
    private readonly SslStream _tls;
    private readonly JoinedTunnel _tunnel;
    private readonly IDisposable _slot;
    private readonly CancellationTokenSource _closed = new();
    private readonly ILogger _logger;
    private readonly Pipe _output = new(new PipeOptions(useSynchronizationContext: false));
    private readonly Task _sender;
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);
    private int _aborted;
    private int _disposed;

    /// <summary>Creates the connection over a finished TLS handshake.</summary>
    /// <param name="tls">The server's TLS over the tunnel, authenticated and checked.</param>
    /// <param name="tunnel">The tunnel under it.</param>
    /// <param name="feature">Who is calling, and which port the tunnel stands for.</param>
    /// <param name="slot">The tunnel's place in the server's limits, freed when the connection ends.</param>
    /// <param name="logger">Where a dropped tunnel is logged, once.</param>
    public TunnelConnection(SslStream tls, JoinedTunnel tunnel, TunnelConnectionFeature feature, IDisposable slot, ILogger logger)
    {
        _logger = logger;
        _tls = tls;
        _tunnel = tunnel;
        _slot = slot;
        ConnectionId = $"tunnel-{Guid.CreateVersion7():N}";
        Transport = new StreamDuplexPipe(
            PipeReader.Create(tls, new StreamPipeReaderOptions(leaveOpen: true)),
            _output.Writer);
        _sender = SendAsync();
        RemoteEndPoint = new IPEndPoint(TunnelAddresses.ForDevice(feature.DeviceKey), 0);
        LocalEndPoint = new IPEndPoint(TunnelAddresses.Local, 0);
        ConnectionClosed = _closed.Token;
        Features = new FeatureCollection();
        Features.Set<IConnectionIdFeature>(this);
        Features.Set<IConnectionTransportFeature>(this);
        Features.Set<IConnectionItemsFeature>(this);
        Features.Set<IConnectionLifetimeFeature>(this);
        Features.Set<IConnectionEndPointFeature>(this);
        Features.Set(feature);
    }

    /// <inheritdoc/>
    public override string ConnectionId { get; set; }

    /// <inheritdoc/>
    public override IFeatureCollection Features { get; }

    /// <inheritdoc/>
    public override IDictionary<object, object?> Items { get; set; } = new ConnectionItems();

    /// <inheritdoc/>
    public override IDuplexPipe Transport { get; set; }

    /// <inheritdoc/>
    public override CancellationToken ConnectionClosed { get; set; }

    /// <inheritdoc/>
    public override EndPoint? LocalEndPoint { get; set; }

    /// <inheritdoc/>
    public override EndPoint? RemoteEndPoint { get; set; }

    /// <summary>
    /// Ends the connection at once (Kestrel's timeouts, a bad request): the tunnel's socket is dropped, so pending reads and
    /// writes end with an error instead of waiting for the device.
    /// </summary>
    /// <param name="abortReason">Why.</param>
    public override void Abort(ConnectionAbortedException abortReason)
    {
        if (Interlocked.Exchange(ref _aborted, 1) != 0)
        {
            return;
        }

        // The tunnel stream's synchronous dispose drops its WebSocket without a close handshake.
        _tunnel.Stream.Dispose();
        ThreadPool.UnsafeQueueUserWorkItem(static source => Cancel(source), _closed, preferLocal: false);
    }

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (Volatile.Read(ref _aborted) == 0)
            {
                // Kestrel completes the output before it disposes the connection: wait until the last byte went into the TLS,
                // so close_notify never overtakes the tail of a response (Connection: close).
                await _output.Writer.CompleteAsync().ConfigureAwait(false);
                await _sender.WaitAsync(DrainTimeout).ConfigureAwait(false);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _tls.ShutdownAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException or System.Net.WebSockets.WebSocketException or TimeoutException)
        {
            // The device is gone already; nothing to say goodbye to.
        }
        finally
        {
            await _tls.DisposeAsync().ConfigureAwait(false);
            await _output.Writer.CompleteAsync().ConfigureAwait(false);
            try
            {
                await _sender.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The sender is stuck on a write that the disposed TLS did not end; the pipe is abandoned.
            }

            await _tunnel.DisposeAsync().ConfigureAwait(false);
            Cancel(_closed);
            _closed.Dispose();
            _slot.Dispose();
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    void IConnectionLifetimeFeature.Abort() => Abort(new ConnectionAbortedException("The tunnelled connection was aborted."));

    /// <summary>
    /// Copies the response from the output pipe into the TLS until the writer completes. A failed write means the tunnel
    /// dropped: the pipe is completed with the error (so Kestrel's next flush returns at once instead of writing again), the
    /// drop is logged once and the connection is marked closed.
    /// </summary>
    private async Task SendAsync()
    {
        var reader = _output.Reader;
        try
        {
            while (true)
            {
                var result = await reader.ReadAsync().ConfigureAwait(false);
                foreach (var segment in result.Buffer)
                {
                    await _tls.WriteAsync(segment).ConfigureAwait(false);
                }

                reader.AdvanceTo(result.Buffer.End);
                if (result.IsCompleted)
                {
                    break;
                }
            }

            await reader.CompleteAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException or System.Net.WebSockets.WebSocketException)
        {
            LogDropped(_logger);
            await reader.CompleteAsync().ConfigureAwait(false);
            Cancel(_closed);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "A relay tunnel dropped while the server was writing to it; the request was ended.")]
    private static partial void LogDropped(ILogger logger);

    private static void Cancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Disposed already: the connection ended.
        }
    }
}
