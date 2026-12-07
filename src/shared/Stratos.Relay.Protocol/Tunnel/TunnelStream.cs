// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// The byte phase of a data connection as a <see cref="Stream"/> (<c>TUNNEL.md</c> section 3.1): writes go out as binary
/// frames of at most <see cref="TunnelProtocol.PeerFrameBytes"/>, reads return the payload of the binary frames as one
/// stream (frame boundaries carry no meaning). The relay's final <see cref="TunnelClose"/>, or its close frame, reads as the
/// end of the stream. One read and one write may run at the same time (what <c>SslStream</c> needs); async only.
/// </summary>
internal sealed class TunnelStream(WebSocket socket, string tunnelId) : Stream
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CloseReplyTimeout = TimeSpan.FromSeconds(30);
    private string? _closeReason;
    private bool _ended;
    private int _disposed;

    /// <summary>Gets the reason the relay gave in its <see cref="TunnelClose"/>, or <c>null</c>.</summary>
    public string? CloseReason => Volatile.Read(ref _closeReason);

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty || _ended)
        {
            return 0;
        }

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            switch (result.MessageType)
            {
                case WebSocketMessageType.Close:
                    _ended = true;
                    return 0;
                case WebSocketMessageType.Text:
                    // The relay's last message. Anything else in text is a broken or hostile relay: the stream ends either way.
                    await ReadCloseAsync(buffer[..result.Count], result.EndOfMessage, cancellationToken).ConfigureAwait(false);
                    _ended = true;
                    return 0;
                default:
                    if (result.Count > 0)
                    {
                        return result.Count;
                    }

                    // An empty binary frame is no end of stream.
                    continue;
            }
        }
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (!buffer.IsEmpty)
        {
            var chunk = buffer[..Math.Min(buffer.Length, TunnelProtocol.PeerFrameBytes)];
            await socket.SendAsync(chunk, WebSocketMessageType.Binary, endOfMessage: true, cancellationToken).ConfigureAwait(false);
            buffer = buffer[chunk.Length..];
        }
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public override void Flush()
    {
        // Every write is sent at once.
    }

    /// <summary>Not supported: the tunnel is async only.</summary>
    /// <param name="buffer">Unused.</param>
    /// <param name="offset">Unused.</param>
    /// <param name="count">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The tunnel stream is async only.");

    /// <summary>Not supported: the tunnel is async only.</summary>
    /// <param name="buffer">Unused.</param>
    /// <param name="offset">Unused.</param>
    /// <param name="count">Unused.</param>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The tunnel stream is async only.");

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>
    /// Ends the tunnel from this side: a normal close (1000), which the relay passes on as <c>closed</c>. When this side closes
    /// first, it then waits (bounded) for the relay's close reply before the connection is dropped: dropping a TCP connection
    /// that still has unread input resets it, and the reset discards the tail of what this side just sent (P8: the end of a
    /// <c>Connection: close</c> response was lost).
    /// </summary>
    /// <returns>A task that completes when the close handshake is done, or the relay is gone.</returns>
    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(CloseTimeout);
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, timeout.Token).ConfigureAwait(false);
            }

            if (socket.State == WebSocketState.CloseSent)
            {
                using var reply = new CancellationTokenSource(CloseReplyTimeout);
                await WaitForCloseReplyAsync(reply.Token).ConfigureAwait(false);
            }
        }
        catch (WebSocketException)
        {
            // The relay is gone already.
        }
        catch (OperationCanceledException)
        {
            // The relay did not take the close in time; disposing the socket aborts it.
        }
        catch (InvalidOperationException)
        {
            // A read of this stream is still receiving and will see the reply itself.
        }
        finally
        {
            socket.Dispose();
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            // A synchronous dispose cannot wait for the close handshake: the connection is cut, which the relay also reads as "closed".
            socket.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task WaitForCloseReplyAsync(CancellationToken cancellationToken)
    {
        var scratch = new byte[1024];
        while (socket.State == WebSocketState.CloseSent)
        {
            // Whatever the relay still sends is dropped; the reply to our close is the last thing it says.
            await socket.ReceiveAsync(scratch, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReadCloseAsync(Memory<byte> first, bool endOfMessage, CancellationToken cancellationToken)
    {
        var text = new byte[RelayProtocol.MaxMessageBytes + 1];
        var count = Math.Min(first.Length, text.Length);
        first.Span[..count].CopyTo(text);
        while (!endOfMessage && count <= RelayProtocol.MaxMessageBytes)
        {
            var result = await socket.ReceiveAsync(text.AsMemory(count), cancellationToken).ConfigureAwait(false);
            count += result.Count;
            endOfMessage = result.EndOfMessage || result.MessageType == WebSocketMessageType.Close;
        }

        // The payload buffer held relay text, never peer bytes: clear it so the caller does not see it as data.
        first.Span.Clear();
        if (count <= RelayProtocol.MaxMessageBytes
            && TunnelMessageReader.TryReadTunnelClose(text.AsSpan(0, count), out var close, out _)
            && string.Equals(close.Tunnel, tunnelId, StringComparison.Ordinal))
        {
            Volatile.Write(ref _closeReason, close.Reason);
        }
    }
}
