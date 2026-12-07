// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>
/// Tests for the loopback media listener on a real socket: where it listens, ranges over real HTTP, revocation, and
/// what reaches the log.
/// </summary>
public sealed class LoopbackMediaServerTests : IAsyncLifetime
{
    private const string FilePath = "Music/Artist/01 Track.flac";

    private static readonly byte[] Content = Enumerable.Range(0, 1 << 20).Select(index => (byte)(index % 251)).ToArray();

    private readonly MediaInputWorld _world = new();
    private readonly HttpClient _client = new(new SocketsHttpHandler { UseProxy = false });

    /// <inheritdoc/>
    public ValueTask InitializeAsync()
    {
        _world.Remote.Add(FilePath, Content);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _world.DisposeAsync();
    }

    /// <summary>Verifies that the listener does not run before anyone needs it.</summary>
    [Fact]
    public async Task Resolve_LocalRoot_DoesNotStartListener()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("stratos-nsrc04-");
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory.FullName, "a.mkv"), [1, 2, 3], TestContext.Current.CancellationToken);
            var root = new Core.Storage.StorageRoot(Sdk.Libraries.StorageKind.Local, directory.FullName);

            // Act
            using var lease = (await _world.Resolver.ResolveAsync(root, "a.mkv", cancellationToken: TestContext.Current.CancellationToken)).Value;

            // Assert
            lease.Input.Kind.Should().Be(MediaInputKind.File);
            _world.Log.Entries.Should().NotContain(entry => entry.Message.Contains("loopback media listener", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Verifies that the listener is on 127.0.0.1 and on a port of its own.</summary>
    [Fact]
    public async Task GetBaseAddressAsync_Started_IsIpv4LoopbackOnly()
    {
        // Act
        var address = await _world.Server.GetBaseAddressAsync(TestContext.Current.CancellationToken);

        // Assert
        address.Host.Should().Be("127.0.0.1");
        address.Port.Should().BePositive();
        address.AbsolutePath.Should().Be("/");
        (await _world.Server.GetBaseAddressAsync(TestContext.Current.CancellationToken)).Should().Be(address, "the listener starts once");
    }

    /// <summary>
    /// Verifies that the listener cannot be reached from another host: a connection to the port on any of this machine's
    /// non-loopback addresses is refused, because the socket is bound to 127.0.0.1 only.
    /// </summary>
    [Fact]
    public async Task Listener_ConnectOnNonLoopbackAddress_IsRefused()
    {
        // Arrange
        var port = (await _world.Server.GetBaseAddressAsync(TestContext.Current.CancellationToken)).Port;
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(card => card.OperationalStatus == OperationalStatus.Up)
            .SelectMany(card => card.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => !IPAddress.IsLoopback(address) && !address.IsIPv6LinkLocal)
            .ToArray();
        Assert.SkipWhen(addresses.Length == 0, "This machine has no non-loopback address to connect from; the reachability test was skipped.");

        foreach (var address in addresses)
        {
            // Act
            using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            var connect = async () => await socket.ConnectAsync(new IPEndPoint(address, port), TestContext.Current.CancellationToken);

            // Assert
            (await connect.Should().ThrowAsync<SocketException>($"{address} is not loopback"))
                .Which.SocketErrorCode.Should().Be(SocketError.ConnectionRefused);
        }
    }

    /// <summary>Verifies over real HTTP that a range in the middle of a file returns exactly those bytes.</summary>
    [Fact]
    public async Task Get_RangeInTheMiddle_ReturnsThoseBytes()
    {
        // Arrange
        using var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        lease.Input.Kind.Should().Be(MediaInputKind.LoopbackHttp);
        using var request = new HttpRequestMessage(HttpMethod.Get, lease.Input.Location);
        request.Headers.Range = new RangeHeaderValue(500_000, 565_535);

        // Act
        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        response.Content.Headers.ContentRange.Should().Be(new ContentRangeHeaderValue(500_000, 565_535, Content.Length));
        response.Headers.AcceptRanges.Should().Equal("bytes");
        response.Headers.Server.Should().BeEmpty();
        body.Should().Equal(Content[500_000..565_536]);
    }

    /// <summary>Verifies that the URL stops working when the job disposes its lease.</summary>
    [Fact]
    public async Task Get_AfterLeaseDisposed_Returns404()
    {
        // Arrange
        var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        var url = lease.Input.Location;
        (await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)).Dispose();

        // Act
        lease.Dispose();
        using var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        _world.Leases.Count.Should().Be(0);
    }

    /// <summary>Verifies that disposing a lease aborts a response that is still being sent.</summary>
    [Fact]
    public async Task Get_LeaseDisposedWhileReading_AbortsResponse()
    {
        // Arrange
        var big = new byte[64 << 20];
        _world.Remote.Add("big.mkv", big);
        var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, "big.mkv", cancellationToken: TestContext.Current.CancellationToken)).Value;
        using var response = await _client.GetAsync(lease.Input.Location, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);
        await using var body = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        var buffer = new byte[81920];
        await body.ReadAtLeastAsync(buffer, 1, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        lease.Dispose();
        var readAll = async () =>
        {
            while (await body.ReadAsync(buffer, TestContext.Current.CancellationToken) > 0)
            {
            }
        };

        // Assert
        await readAll.Should().ThrowAsync<IOException>();
    }

    /// <summary>
    /// Verifies that no token reaches the log at any level, through any request the listener answers: the framework's
    /// request lines are kept out, and the listener's own lines name the lease ID only.
    /// </summary>
    [Fact]
    public async Task Requests_AnyOutcome_NoTokenInLog()
    {
        // Arrange
        using var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        var url = new Uri(lease.Input.Location);
        var token = url.Query["?token=".Length..];

        // Act: a good request, a range, a wrong path with the right token, a wrong method, and an offline root.
        (await _client.GetAsync(url, TestContext.Current.CancellationToken)).Dispose();
        using (var ranged = new HttpRequestMessage(HttpMethod.Get, url))
        {
            ranged.Headers.Range = new RangeHeaderValue(10, 20);
            (await _client.SendAsync(ranged, TestContext.Current.CancellationToken)).Dispose();
        }

        (await _client.GetAsync(new Uri(url, $"/media/x/y?token={token}"), TestContext.Current.CancellationToken)).Dispose();
        (await _client.PostAsync(url, null, TestContext.Current.CancellationToken)).Dispose();
        _world.Remote.Offline = true;
        (await _client.GetAsync(url, TestContext.Current.CancellationToken)).Dispose();

        // Assert
        _world.Log.Entries.Should().Contain(entry => entry.Message.Contains("loopback media listener", StringComparison.Ordinal));
        _world.Log.Entries.Should().Contain(entry => entry.Message.Contains("storage.offline", StringComparison.Ordinal));
        _world.Log.Entries.Should().NotContain(entry => entry.Message.Contains(token, StringComparison.Ordinal)
            || (entry.Exception != null && entry.Exception.ToString().Contains(token, StringComparison.Ordinal)));
        lease.Input.ToString().Should().NotContain(token);
    }
}
