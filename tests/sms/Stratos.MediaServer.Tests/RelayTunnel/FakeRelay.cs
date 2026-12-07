// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Stratos.Relay.Protocol;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.MediaServer.Tests.RelayTunnel;

/// <summary>
/// An in-process relay that speaks just enough of the protocol for the server's side of a tunnel (the server tests may not
/// reference the relay project): a hello and a welcome on <c>/relay</c>, <c>tunnel.open</c> when a test asks, and on
/// <c>/relay/tunnel</c> the join, after which the test holds the server's data connection and plays the device.
/// It checks nothing the server sends beyond the join secret: what is under test is the server.
/// </summary>
internal sealed class FakeRelay : IAsyncDisposable
{
    /// <summary>The relay ID the fake announces.</summary>
    public const string RelayId = "relay.test.example.org";

    private readonly WebApplication _app;
    private readonly bool _announceMediaRelay;
    private readonly TaskCompletionSource<WebSocket> _registered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _send = new(1, 1);

    private FakeRelay(WebApplication app, bool announceMediaRelay)
    {
        _app = app;
        _announceMediaRelay = announceMediaRelay;
    }

    /// <summary>Gets what the server sent on its signaling connection after the welcome.</summary>
    public Channel<byte[]> Received { get; } = Channel.CreateUnbounded<byte[]>();

    /// <summary>Gets the signaling endpoint.</summary>
    public Uri SignalingUri => new(_app.Urls.First().Replace("http://", "ws://", StringComparison.Ordinal) + "/relay");

    /// <summary>Starts a fake relay on a free loopback port.</summary>
    /// <param name="announceMediaRelay">Whether the welcome lists <c>media-relay</c>.</param>
    /// <param name="cancellationToken">Token to cancel the start.</param>
    /// <returns>The running relay.</returns>
    public static async Task<FakeRelay> StartAsync(bool announceMediaRelay, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var relay = new FakeRelay(app, announceMediaRelay);
        app.UseWebSockets();
        app.Map(TunnelProtocol.Path, relay.DataAsync);
        app.Map("/relay", relay.SignalingAsync);
        await app.StartAsync(cancellationToken);
        return relay;
    }

    /// <summary>Waits until the server is registered.</summary>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>A task that completes when the welcome is sent.</returns>
    public Task WaitRegisteredAsync(CancellationToken cancellationToken) => _registered.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);

    /// <summary>Announces a tunnel to the server.</summary>
    /// <param name="clientKey">The device key the relay claims.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns>The tunnel ID.</returns>
    public async Task<string> OpenTunnelAsync(string clientKey, CancellationToken cancellationToken)
    {
        var socket = await _registered.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
        var tunnel = RelayEncoding.Encode(RandomNumberGenerator.GetBytes(16));
        var join = RelayEncoding.Encode(RandomNumberGenerator.GetBytes(32));
        _pending[tunnel] = new Pending(join);
        await SendAsync(socket, TunnelMessageWriter.Write(new TunnelOpen(tunnel, clientKey, join)), cancellationToken);
        return tunnel;
    }

    /// <summary>Waits for the server to join a tunnel and returns its data connection, in the byte phase.</summary>
    /// <param name="tunnel">The tunnel ID.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The server's data connection.</returns>
    public Task<WebSocket> WaitJoinedAsync(string tunnel, CancellationToken cancellationToken) =>
        _pending[tunnel].Joined.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);

    /// <summary>Waits for the server's <c>tunnel.refuse</c> of a tunnel, skipping its other messages.</summary>
    /// <param name="tunnel">The tunnel ID.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>A task that completes when the refusal came.</returns>
    public async Task WaitRefusedAsync(string tunnel, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (true)
        {
            var message = await Received.Reader.ReadAsync(timeout.Token);
            if (TunnelMessageReader.TryReadTunnelRefuse(message, out var refuse, out _) && refuse.Tunnel == tunnel)
            {
                return;
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _stop.TrySetResult();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _send.Dispose();
    }

    private async Task SignalingAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync(RelayProtocol.SubProtocol);
        await SendAsync(socket, RelayMessageWriter.Write(new RelayHello(RelayId, RelayEncoding.Encode(RandomNumberGenerator.GetBytes(RelayProtocol.NonceBytes)))), CancellationToken.None);
        if (await ReceiveAsync(socket) is null)
        {
            return;
        }

        string[] capabilities = _announceMediaRelay ? [RelayCapabilities.ConnectionHelp, RelayCapabilities.MediaRelay] : [RelayCapabilities.ConnectionHelp];
        await SendAsync(socket, RelayMessageWriter.Write(new RelayWelcome(capabilities)), CancellationToken.None);
        _registered.TrySetResult(socket);
        while (await ReceiveAsync(socket) is { } message)
        {
            Received.Writer.TryWrite(message);
        }
    }

    private async Task DataAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync(RelayProtocol.SubProtocol);
        await socket.SendAsync(RelayMessageWriter.Write(new RelayHello(RelayId, RelayEncoding.Encode(RandomNumberGenerator.GetBytes(RelayProtocol.NonceBytes)))), WebSocketMessageType.Text, true, CancellationToken.None);
        var message = await ReceiveAsync(socket);
        if (message is null
            || !TunnelMessageReader.TryReadServerJoin(message, out var join, out _)
            || !_pending.TryGetValue(join.Tunnel, out var pending)
            || pending.Join != join.Join)
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, null, CancellationToken.None);
            return;
        }

        await socket.SendAsync(TunnelMessageWriter.Write(new TunnelReady(join.Tunnel)), WebSocketMessageType.Text, true, CancellationToken.None);
        pending.Joined.TrySetResult(socket);

        // The request must stay open while the test uses the socket.
        await _stop.Task;
    }

    private async Task SendAsync(WebSocket socket, byte[] message, CancellationToken cancellationToken)
    {
        await _send.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
        finally
        {
            _send.Release();
        }
    }

    private static async Task<byte[]?> ReceiveAsync(WebSocket socket)
    {
        var buffer = new byte[RelayProtocol.MaxMessageBytes];
        var count = 0;
        try
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(buffer.AsMemory(count), CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return null;
                }

                count += result.Count;
                if (result.EndOfMessage)
                {
                    return buffer[..count];
                }
            }
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    private sealed record Pending(string Join)
    {
        public TaskCompletionSource<WebSocket> Joined { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
