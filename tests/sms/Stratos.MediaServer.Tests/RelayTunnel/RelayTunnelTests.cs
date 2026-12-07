// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSec.Cryptography;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.RelayTunnel;
using Stratos.Relay.Protocol;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.MediaServer.Tests.RelayTunnel;

/// <summary>
/// Runs the tunnel tests apart from the other server tests: their 20-second reads timed out in the full parallel suite
/// (2026-10-31) while the class alone passed every time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RelayTunnelGroup
{
    /// <summary>The collection name.</summary>
    public const string Name = "Relay tunnel";
}

/// <summary>
/// Tests the server's side of the media relay tunnel (job P3, TUNNEL.md sections 4, 6.2 and 7) through an in-process relay:
/// the device's TLS reaches Kestrel as a remote connection, never the administration listener, and only for allowed keys.
/// </summary>
[Collection(RelayTunnelGroup.Name)]
public sealed class RelayTunnelTests : IAsyncLifetime
{
    private const string EchoPath = "/test/tunnel-echo";
    private const string EndlessPath = "/test/tunnel-endless";
    private const string BigPath = "/test/tunnel-big";
    private const int BigBytes = 10 * 1024 * 1024;
    private readonly Key _device = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Key _secondDevice = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Key _stranger = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly List<IAsyncDisposable> _disposables = [];
    private readonly List<TestHost> _hosts = [];
    private readonly CollectingLoggerProvider _logs = new();
    private readonly TaskCompletionSource _endlessEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _echoHits;
    private WebSocket? _joinedSocket;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        for (var i = _disposables.Count - 1; i >= 0; i--)
        {
            await _disposables[i].DisposeAsync();
        }

        foreach (var host in _hosts)
        {
            host.Dispose();
        }

        _device.Dispose();
        _secondDevice.Dispose();
        _stranger.Dispose();
    }

    /// <summary>
    /// The job's acceptance test: a request through the relay reaches a minimal endpoint over the server's TLS, as a remote
    /// caller on the media port (not the administration port), with the plain-HTTP scheme the helper's player used.
    /// </summary>
    [Fact]
    public async Task Request_ThroughTunnel_ReachesEndpointAsRemoteCaller()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device);
        var response = await SendAsync(tls, EchoPath);

        // Assert
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        var mediaPort = new Uri(running.App.Urls.First()).Port;
        response.Status.Should().Be(200);
        response.Body.Should().Be($"local=False|port={mediaPort}|scheme=http|tunnel=True");
        mediaPort.Should().NotBe(adminPort);
    }

    /// <summary>
    /// Verifies a 10 MB response sent with <c>Connection: close</c> (the server closes the TLS right after its last byte)
    /// arrives whole and byte for byte (P7 found it cut at about 5.7 MB).
    /// </summary>
    [Fact]
    public async Task LargeResponse_WithConnectionClose_ArrivesWhole()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device);
        await tls.WriteAsync(Encoding.ASCII.GetBytes($"GET {BigPath} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"), Ct);
        await tls.FlushAsync(Ct);
        using var received = new MemoryStream();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await tls.CopyToAsync(received, timeout.Token);
        await ReplyToCloseAsync();

        // Assert
        var all = received.ToArray();
        var bodyStart = FindBodyStart(all);
        bodyStart.Should().BePositive();
        (all.Length - bodyStart).Should().Be(BigBytes);
        for (var i = 0; i < BigBytes; i++)
        {
            if (all[bodyStart + i] != (byte)(i % 251))
            {
                Assert.Fail($"The body differs at byte {i}.");
            }
        }
    }

    /// <summary>
    /// Verifies that when the tunnel drops under a response that is still being written, the request ends at once (its token
    /// fires, the handler stops writing) and the drop is logged once, with no write failure logged by Kestrel (P7: about
    /// 39,000 failed writes and 1.5 million log lines in an hour).
    /// </summary>
    [Fact]
    public async Task TunnelDropsDuringResponse_RequestEndsAtOnce_DropLoggedOnce()
    {
        // Arrange
        var (relay, running) = await StartAsync();
        await using var tls = await OpenAsync(relay, running, _device, _device);
        await tls.WriteAsync(Encoding.ASCII.GetBytes($"GET {EndlessPath} HTTP/1.1\r\nHost: localhost\r\n\r\n"), Ct);
        await tls.FlushAsync(Ct);
        await tls.ReadExactlyAsync(new byte[128 * 1024], Ct);

        // Act
        _joinedSocket!.Abort();
        await _endlessEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);

        // Assert
        _logs.Entries.Count(entry => entry.Category.Contains("RelayTunnel", StringComparison.Ordinal) && entry.Message.Contains("dropped", StringComparison.Ordinal))
            .Should().Be(1);
        _logs.Entries.Where(entry => entry.Category.Contains("Kestrel", StringComparison.Ordinal) && entry.Level >= LogLevel.Warning)
            .Select(entry => $"{entry.Level} {entry.Category}: {entry.Message} {entry.Exception?.GetType().Name}")
            .Should().BeEmpty();
    }

    /// <summary>Verifies D-37: an administration route through a tunnel is a plain 404, as on the media port of a stranger.</summary>
    [Fact]
    public async Task AdminRoute_ThroughTunnel_IsNotFound()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device);
        var response = await SendAsync(tls, "/api/v1/accounts");

        // Assert
        response.Status.Should().Be(404);
    }

    /// <summary>Verifies the DNS-rebinding guard: a Host that is not the device's loopback gets 400.</summary>
    [Fact]
    public async Task ForeignHost_ThroughTunnel_IsBadRequest()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device);
        var response = await SendAsync(tls, EchoPath, host: "attacker.example:8096");

        // Assert
        response.Status.Should().Be(400);
    }

    /// <summary>Verifies forwarded headers from a tunnel are dropped, even when the server trusts every proxy.</summary>
    [Fact]
    public async Task ForwardedHeaders_ThroughTunnel_AreIgnored()
    {
        // Arrange
        var (relay, running) = await StartAsync("--Stratos:Network:TrustedProxies:0=::/0", "--Stratos:Network:TrustedProxies:1=0.0.0.0/0");

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device);
        var response = await SendAsync(tls, EchoPath, extraHeaders: "X-Forwarded-For: 192.168.1.20\r\n");

        // Assert
        response.Status.Should().Be(200);
        response.Body.Should().StartWith("local=False|");
    }

    /// <summary>Verifies the server name picks the Jellyfin-compatible port, so its API works through the tunnel unchanged.</summary>
    [Fact]
    public async Task JellyfinServerName_ThroughTunnel_ReachesTheCompatiblePort()
    {
        // Arrange
        var (relay, running) = await StartAsync(
            "--urls=http://127.0.0.1:0;http://127.0.0.1:0",
            $"--Plugins:jellyfin_compat:HttpPort={TestHost.DynamicCompatPortMarker}");

        // Act
        await using var tls = await OpenAsync(relay, running, _device, _device, TunnelAddresses.JellyfinServerName);
        var response = await SendAsync(tls, "/System/Info/Public");

        // Assert
        response.Status.Should().Be(200);
        response.Body.Should().Contain("\"Id\"");
    }

    /// <summary>Verifies a device key that is not on the server's own list is refused at <c>tunnel.open</c>, before any join.</summary>
    [Fact]
    public async Task DeviceKeyNotOnList_IsRefusedAtOpen()
    {
        // Arrange
        var (relay, _) = await StartAsync();

        // Act
        var tunnel = await relay.OpenTunnelAsync(KeyOf(_stranger), Ct);
        var refused = relay.WaitRefusedAsync(tunnel, Ct);

        // Assert
        await refused;
    }

    /// <summary>Verifies the owner's switch: without <c>AllowMediaRelay</c> every tunnel is refused.</summary>
    [Fact]
    public async Task MediaRelayNotAllowed_TunnelIsRefused()
    {
        // Arrange
        var (relay, _) = await StartAsync("--Stratos:Relay:AllowMediaRelay=false");

        // Act
        var tunnel = await relay.OpenTunnelAsync(KeyOf(_device), Ct);

        // Assert
        await relay.WaitRefusedAsync(tunnel, Ct);
    }

    /// <summary>Verifies a device certificate endorsed by a key not on the list fails the TLS check: no byte reaches Kestrel.</summary>
    [Fact]
    public async Task CertificateOfKeyNotOnList_IsRefusedAtTls()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        var answered = await TryRequestAsync(relay, running, claimed: _device, endorsing: _stranger);

        // Assert
        answered.Should().BeFalse();
        Volatile.Read(ref _echoHits).Should().Be(0, "no byte may reach the HTTP stack");
    }

    /// <summary>
    /// Verifies the relay's claim is checked: <c>tunnel.open</c> names one allowed device, the certificate is another's,
    /// so the relay lied and the tunnel ends.
    /// </summary>
    [Fact]
    public async Task ClaimedKeyDiffersFromCertificate_EndsTheTunnel()
    {
        // Arrange
        var (relay, running) = await StartAsync();

        // Act
        var answered = await TryRequestAsync(relay, running, claimed: _device, endorsing: _secondDevice);

        // Assert
        answered.Should().BeFalse();
        Volatile.Read(ref _echoHits).Should().Be(0, "no byte may reach the HTTP stack");
    }

    /// <summary>Verifies the server's per-device limit: past it, the next tunnel is refused.</summary>
    [Fact]
    public async Task PerDeviceLimit_NextTunnelIsRefused()
    {
        // Arrange
        var (relay, running) = await StartAsync("--Stratos:Relay:MaxTunnelsPerDevice=1");
        await using var first = await OpenAsync(relay, running, _device, _device);

        // Act
        var tunnel = await relay.OpenTunnelAsync(KeyOf(_device), Ct);

        // Assert
        await relay.WaitRefusedAsync(tunnel, Ct);
    }

    /// <summary>Verifies the connector is off by default: no relay connection, no tunnel transport.</summary>
    [Fact]
    public async Task NoRelayConfigured_ConnectorIsOff()
    {
        // Arrange
        using var host = TestHost.Create();

        // Act
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Assert
        running.App.Services.GetService<RelayConnectorService>().Should().BeNull();
        running.App.Services.GetService<TunnelDispatcher>().Should().BeNull();
    }

    private static int FindBodyStart(byte[] response)
    {
        ReadOnlySpan<byte> marker = "\r\n\r\n"u8;
        var index = response.AsSpan().IndexOf(marker);
        return index < 0 ? -1 : index + marker.Length;
    }

    private static string KeyOf(Key key) => RelayEncoding.Encode(key.PublicKey.Export(KeyBlobFormat.RawPublicKey));

    private async Task<(FakeRelay Relay, RunningHost Running)> StartAsync(params string[] extraArgs)
    {
        var relay = await FakeRelay.StartAsync(announceMediaRelay: true, Ct);
        _disposables.Add(relay);
        string[] args =
        [
            $"--Stratos:Relay:Url={relay.SignalingUri}",
            $"--Stratos:Relay:RelayId={FakeRelay.RelayId}",
            "--Stratos:Relay:AllowPlainWebSocket=true",
            "--Stratos:Relay:AllowMediaRelay=true",
            $"--Stratos:Relay:DeviceKeys:0={KeyOf(_device)}",
            $"--Stratos:Relay:DeviceKeys:1={KeyOf(_secondDevice)}",
            .. extraArgs,
        ];
        var host = TestHost.Create(args);
        host.Builder.Logging.AddProvider(_logs);
        _hosts.Add(host);
        var running = await host.StartAsync(
            app =>
            {
                app.MapGet(EchoPath, (HttpContext context) =>
                {
                    Interlocked.Increment(ref _echoHits);
                    return $"local={RequestOrigin.GetCaller(context).IsLocalNetwork}|port={context.Connection.LocalPort}|scheme={context.Request.Scheme}"
                        + $"|tunnel={context.Features.Get<TunnelConnectionFeature>() is not null}";
                });
                app.MapGet(EndlessPath, async (HttpContext context) =>
                {
                    try
                    {
                        var chunk = new byte[16 * 1024];
                        while (!context.RequestAborted.IsCancellationRequested)
                        {
                            await context.Response.Body.WriteAsync(chunk, context.RequestAborted);
                            await context.Response.Body.FlushAsync(context.RequestAborted);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        // The request ended: what the test waits for.
                    }
                    finally
                    {
                        _endlessEnded.TrySetResult();
                    }
                });
                app.MapGet(BigPath, async (HttpContext context) =>
                {
                    // Like a media file: the framework streams it from disk, and the handler returns with the last bytes still queued.
                    var file = Path.Combine(Path.GetTempPath(), $"stratos-tunnel-big-{Guid.CreateVersion7():N}.bin");
                    var data = new byte[BigBytes];
                    for (var i = 0; i < data.Length; i++)
                    {
                        data[i] = (byte)(i % 251);
                    }

                    await File.WriteAllBytesAsync(file, data);
                    try
                    {
                        context.Response.ContentLength = BigBytes;
                        await context.Response.SendFileAsync(file, context.RequestAborted);
                    }
                    finally
                    {
                        File.Delete(file);
                    }
                });
            },
            Ct);
        _disposables.Add(running);
        await relay.WaitRegisteredAsync(Ct);
        return (relay, running);
    }

    /// <summary>Plays the device: asks the relay for a tunnel, then runs the device's TLS over the server's data connection.</summary>
    private async Task<SslStream> OpenAsync(FakeRelay relay, RunningHost running, Key claimed, Key endorsing, string serverName = TunnelAddresses.MediaServerName)
    {
        var identity = running.App.Services.GetRequiredService<IServerIdentity>();
        var serverKey = identity.IdentityKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var tunnel = await relay.OpenTunnelAsync(KeyOf(claimed), Ct);
        var socket = await relay.WaitJoinedAsync(tunnel, Ct);
        _joinedSocket = socket;
        var now = TimeProvider.System.GetUtcNow();
        var certificate = TunnelCertificate.Create(TunnelCertificateRole.Device, endorsing, identity.Id, now.AddMinutes(-1), now.AddHours(1));
        var tls = new SslStream(WebSocketStream.Create(socket, WebSocketMessageType.Binary, ownsWebSocket: false));
        try
        {
            await tls.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions
                {
                    TargetHost = serverName,
                    ClientCertificateContext = SslStreamCertificateContext.Create(certificate, additionalCertificates: null, offline: true),
                    EnabledSslProtocols = SslProtocols.Tls13,
                    ApplicationProtocols = [SslApplicationProtocol.Http11],
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    RemoteCertificateValidationCallback = (_, presented, chain, _) =>
                        TunnelCertificate.Check(presented, chain, TunnelCertificateRole.Server, identity.Id, serverKey, TimeProvider.System.GetUtcNow()) == TunnelCertificateError.None,
                },
                Ct);

            // TLS 1.3 sends the server's verdict on the client certificate after the client's Finished: a refusal shows on the first read.
            return tls;
        }
        catch
        {
            await tls.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a tunnel and sends a request to the echo endpoint. In TLS 1.3 the server judges the client certificate after the
    /// client's handshake has finished, so a refusal shows as an error or an empty answer on the first read.
    /// </summary>
    /// <returns><c>true</c> when an HTTP answer came back.</returns>
    private async Task<bool> TryRequestAsync(FakeRelay relay, RunningHost running, Key claimed, Key endorsing)
    {
        try
        {
            await using var tls = await OpenAsync(relay, running, claimed, endorsing);
            await tls.WriteAsync(Encoding.ASCII.GetBytes($"GET {EchoPath} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"), Ct);
            using var buffer = new MemoryStream();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await tls.CopyToAsync(buffer, timeout.Token);
            await ReplyToCloseAsync();
            return buffer.Length > 0;
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException or WebSocketException)
        {
            return false;
        }
    }

    /// <summary>Sends one HTTP/1.1 request and reads the response to the end (the server closes after it).</summary>
    private async Task<(int Status, string Body)> SendAsync(SslStream tls, string path, string host = "localhost:8096", string extraHeaders = "")
    {
        var request = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: {host}\r\n{extraHeaders}Connection: close\r\n\r\n");
        await tls.WriteAsync(request, Ct);
        await tls.FlushAsync(Ct);
        using var buffer = new MemoryStream();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await tls.CopyToAsync(buffer, timeout.Token);
        await ReplyToCloseAsync();
        var text = Encoding.UTF8.GetString(buffer.ToArray());
        var status = int.Parse(text.AsSpan(9, 3), System.Globalization.CultureInfo.InvariantCulture);
        var bodyStart = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        var body = text[bodyStart..];
        if (text.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase))
        {
            body = Dechunk(body);
        }

        return (status, body);
    }

    /// <summary>
    /// Plays the relay's half of the close handshake. After a <c>Connection: close</c> answer the server ends the TLS first
    /// (the reader sees the end of the stream), then closes the WebSocket and waits up to 30 s for the reply
    /// (<c>TunnelStream.DisposeAsync</c>, P8). The in-process relay never replied, so every such test ended only when that
    /// wait ran out: about 32 s alone, past the limits of the full run (GAPS #129).
    /// </summary>
    private async Task ReplyToCloseAsync()
    {
        if (_joinedSocket is not { } socket)
        {
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var scratch = new byte[1024];
            while (socket.State == WebSocketState.Open)
            {
                await socket.ReceiveAsync(scratch, timeout.Token);
            }

            if (socket.State == WebSocketState.CloseReceived)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, timeout.Token);
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException && !Ct.IsCancellationRequested)
        {
            // The server's side is gone or took no close: the test's own assertions decide.
        }
    }

    private static string Dechunk(string chunked)
    {
        var result = new StringBuilder();
        var position = 0;
        while (position < chunked.Length)
        {
            var lineEnd = chunked.IndexOf("\r\n", position, StringComparison.Ordinal);
            var size = Convert.ToInt32(chunked[position..lineEnd], 16);
            if (size == 0)
            {
                break;
            }

            result.Append(chunked, lineEnd + 2, size);
            position = lineEnd + 2 + size + 2;
        }

        return result.ToString();
    }
}
