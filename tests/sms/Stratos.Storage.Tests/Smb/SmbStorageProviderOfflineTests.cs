// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Smb;

namespace Stratos.Storage.Tests.Smb;

/// <summary>
/// What the SMB provider does when there is no SMB server to talk to. These tests need no Samba: they use
/// closed ports, names that cannot resolve, and a listener that accepts a connection and hangs up.
/// </summary>
public sealed class SmbStorageProviderOfflineTests
{
    private static readonly SmbStorageOptions _quick = new()
    {
        ConnectTimeout = TimeSpan.FromSeconds(2),
        ResponseTimeout = TimeSpan.FromSeconds(1),
    };

    /// <summary>Verifies that a server that refuses the connection is offline for every operation.</summary>
    [Fact]
    public async Task AllOperations_PortIsClosed_ReturnOffline()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var provider = new SmbStorageProvider(_quick, TimeProvider.System);
        var root = new StorageRoot(StorageKind.Smb, $"smb://127.0.0.1:{GetClosedPort()}/media");

        // Act
        var list = await provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var stat = await provider.StatAsync(root, "film.mkv", cancellationToken);
        var open = await provider.OpenReadAsync(root, "film.mkv", cancellationToken);

        // Assert
        StorageErrors.IsOffline(list.Error).Should().BeTrue();
        list.Error.Message.Should().Contain("does not answer");
        StorageErrors.IsOffline(stat.Error).Should().BeTrue();
        StorageErrors.IsOffline(open.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a host name that does not resolve is offline, not an exception.</summary>
    [Fact]
    public async Task ListAsync_HostNameDoesNotResolve_ReturnsOffline()
    {
        // Arrange
        using var provider = new SmbStorageProvider(_quick, TimeProvider.System);
        var root = new StorageRoot(StorageKind.Smb, "smb://no-such-server.invalid/media");

        // Act
        var result = await provider.ListAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a location that is not an SMB address is offline, and that no credentials in a URL are accepted.</summary>
    /// <param name="location">A local path, another scheme, an address without a share, and one with a password in it.</param>
    [Theory]
    [InlineData("/mnt/media")]
    [InlineData("https://nas/media")]
    [InlineData("smb://nas")]
    [InlineData("smb://user:secret@nas/media")]
    public async Task StatAsync_LocationIsNotAnSmbAddress_ReturnsOffline(string location)
    {
        // Arrange
        using var provider = new SmbStorageProvider(_quick, TimeProvider.System);

        // Act
        var result = await provider.StatAsync(new(StorageKind.Smb, location), StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
        result.Error.Message.Should().NotContain("secret");
    }

    /// <summary>Verifies that an invalid path is refused before anything is sent, also for a server that cannot be reached.</summary>
    /// <param name="path">A traversal, an alternate data stream, and a wildcard.</param>
    [Theory]
    [InlineData("../other-share/file")]
    [InlineData("film.mkv:stream")]
    [InlineData("Movies/*")]
    public async Task AllOperations_InvalidPath_ReturnPathInvalidWithoutConnecting(string path)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var listener = new HangUpListener();
        using var provider = new SmbStorageProvider(_quick, TimeProvider.System);
        var root = new StorageRoot(StorageKind.Smb, $"smb://127.0.0.1:{listener.Port}/media");

        // Act
        var list = await provider.ListAsync(root, path, cancellationToken);
        var stat = await provider.StatAsync(root, path, cancellationToken);
        var open = await provider.OpenReadAsync(root, path, cancellationToken);

        // Assert
        list.Error.Should().Be(StorageErrors.PathInvalid);
        stat.Error.Should().Be(StorageErrors.PathInvalid);
        open.Error.Should().Be(StorageErrors.PathInvalid);
        listener.Connections.Should().Be(0);
    }

    /// <summary>Verifies that something that accepts the connection but does not speak SMB2 or SMB3 is offline.</summary>
    [Fact]
    public async Task ListAsync_ServerDoesNotSpeakSmb2_ReturnsOffline()
    {
        // Arrange
        using var listener = new HangUpListener();
        using var provider = new SmbStorageProvider(_quick, TimeProvider.System);
        var root = new StorageRoot(StorageKind.Smb, $"smb://127.0.0.1:{listener.Port}/media");

        // Act
        var result = await provider.ListAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
        result.Error.Message.Should().Contain("SMB1 is not supported");
    }

    /// <summary>
    /// Verifies the backoff: after a failed attempt the share is left alone for 2 s, then 4 s, and calls in
    /// between get the same error without a connection attempt.
    /// </summary>
    [Fact]
    public async Task ListAsync_ShareKeepsFailing_BacksOffBetweenAttempts()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var time = new ManualTimeProvider();
        using var listener = new HangUpListener();
        using var provider = new SmbStorageProvider(_quick, time);
        var root = new StorageRoot(StorageKind.Smb, $"smb://127.0.0.1:{listener.Port}/media");

        // Act
        var first = await provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var afterFirst = listener.Connections;
        var duringPause = await provider.ListAsync(root, "Movies", cancellationToken);
        var afterPausedCall = listener.Connections;

        time.Advance(TimeSpan.FromSeconds(2));
        await provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var afterSecondAttempt = listener.Connections;

        time.Advance(TimeSpan.FromSeconds(3));
        await provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var afterThreeOfFourSeconds = listener.Connections;

        time.Advance(TimeSpan.FromSeconds(1));
        await provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var afterThirdAttempt = listener.Connections;

        // Assert
        afterFirst.Should().BeGreaterThan(0);
        duringPause.Error.Should().Be(first.Error);
        afterPausedCall.Should().Be(afterFirst, "a call during the pause must not touch the network");
        afterSecondAttempt.Should().BeGreaterThan(afterFirst);
        afterThreeOfFourSeconds.Should().Be(afterSecondAttempt, "the second pause is twice as long");
        afterThirdAttempt.Should().BeGreaterThan(afterSecondAttempt);
    }

    /// <summary>Verifies that the backoff of one share does not stop another share on the same server from being tried.</summary>
    [Fact]
    public async Task ListAsync_AnotherShareOnTheSameServer_IsTriedOnItsOwn()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var listener = new HangUpListener();
        using var provider = new SmbStorageProvider(_quick, new ManualTimeProvider());
        await provider.ListAsync(new(StorageKind.Smb, $"smb://127.0.0.1:{listener.Port}/media"), StoragePath.Root, cancellationToken);
        var afterFirstShare = listener.Connections;

        // Act
        await provider.ListAsync(new(StorageKind.Smb, $"smb://127.0.0.1:{listener.Port}/other"), StoragePath.Root, cancellationToken);

        // Assert
        listener.Connections.Should().BeGreaterThan(afterFirstShare);
    }

    private static int GetClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>Accepts TCP connections on a free port, counts them, and closes each at once.</summary>
    private sealed class HangUpListener : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private int _connections;

        public HangUpListener()
        {
            _listener.Start();
            _ = AcceptAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Connections => Volatile.Read(ref _connections);

        public void Dispose() => _listener.Dispose();

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    Interlocked.Increment(ref _connections);
                }
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                // The listener was stopped: the test is over.
            }
        }
    }
}
