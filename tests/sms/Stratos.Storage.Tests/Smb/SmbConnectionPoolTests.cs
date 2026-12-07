// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Sockets;
using Stratos.Core.Storage;
using Stratos.Storage.Smb;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>Which exceptions of the SMB client end a connection (GAPS #87).</summary>
public sealed class SmbConnectionLostTests
{
    /// <summary>Verifies that SMBLibrary's plain exceptions (such as "Not enough credits") end the connection, so it is never handed out again.</summary>
    /// <param name="message">The message SMBLibrary used.</param>
    [Theory]
    [InlineData("Not enough credits")]
    [InlineData("Any other protocol state error")]
    public void IsLost_PlainException_ReturnsTrue(string message)
    {
        // Act
#pragma warning disable CA2201 // SMBLibrary itself throws System.Exception; the test reproduces exactly that.
        var lost = SmbConnection.IsLost(new Exception(message));
#pragma warning restore CA2201

        // Assert
        lost.Should().BeTrue();
    }

    /// <summary>Verifies that a dead socket still counts as lost, and that a programming error does not.</summary>
    [Fact]
    public void IsLost_SocketOrArgumentException_SeparatesThem()
    {
        // Act
        var socket = SmbConnection.IsLost(new SocketException());
        var argument = SmbConnection.IsLost(new ArgumentException("bug"));

        // Assert
        socket.Should().BeTrue();
        argument.Should().BeFalse();
    }
}

/// <summary>The connection pool's slots against the Samba server: a full share fails in time, and streams give their slot back (GAPS #87).</summary>
/// <param name="samba">The server shared by the test assembly.</param>
public sealed class SmbConnectionPoolTests(SambaFixture samba)
{
    /// <summary>Verifies that an operation on a share whose every connection is in use fails as offline after the wait limit, instead of waiting forever.</summary>
    [Fact]
    public async Task OpenReadAsync_EverySlotInUse_ReturnsOfflineAfterTheWaitLimit()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("guest");
        using var provider = new SmbStorageProvider(
            new SmbStorageOptions { MaxConnectionsPerShare = 1, SlotWaitTimeout = TimeSpan.FromMilliseconds(300) },
            TimeProvider.System);
        var first = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);
        first.IsSuccess.Should().BeTrue();
        await using var held = first.Value;

        // Act
        var second = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);

        // Assert
        second.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(second.Error).Should().BeTrue();
    }

    /// <summary>Verifies that streams opened and disposed many times over, some of them read only in part, always give their slot back.</summary>
    [Fact]
    public async Task OpenReadAsync_ManyStreamsDisposed_SlotsComeBack()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("guest");
        using var provider = new SmbStorageProvider(
            new SmbStorageOptions { MaxConnectionsPerShare = 2, SlotWaitTimeout = TimeSpan.FromSeconds(2) },
            TimeProvider.System);
        var buffer = new byte[4096];

        // Act
        for (var round = 0; round < 10; round++)
        {
            var opened = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);
            opened.IsSuccess.Should().BeTrue($"round {round} must find a free slot");
            await using var stream = opened.Value;
            if (round % 2 == 0)
            {
                // A player that reads a little and goes away.
                _ = await stream.ReadAsync(buffer, cancellationToken);
            }
        }

        var last = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);

        // Assert
        last.IsSuccess.Should().BeTrue();
        await last.Value.DisposeAsync();
    }

    /// <summary>Verifies that reads abandoned half-way (canceled token, stream disposed without reading on) never keep a slot: with one slot and many rounds, the next open always succeeds.</summary>
    [Fact]
    public async Task OpenReadAsync_AbortedReads_LeaveNoSlotTaken()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("guest");
        using var provider = new SmbStorageProvider(
            new SmbStorageOptions { MaxConnectionsPerShare = 1, SlotWaitTimeout = TimeSpan.FromSeconds(2) },
            TimeProvider.System);
        var buffer = new byte[4096];

        // Act
        for (var round = 0; round < 12; round++)
        {
            var opened = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);
            opened.IsSuccess.Should().BeTrue($"round {round} must find the one slot free");
            await using var stream = opened.Value;
            using var aborted = new CancellationTokenSource();
            await aborted.CancelAsync();
            await FluentActions.Awaiting(async () => await stream.ReadAsync(buffer, aborted.Token))
                .Should().ThrowAsync<OperationCanceledException>();
        }

        // An open that is canceled before it starts must not take the slot either.
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();
        await FluentActions.Awaiting(() => provider.OpenReadAsync(root, SeededTree.Film, gone.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        var last = await provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);

        // Assert
        last.IsSuccess.Should().BeTrue();
        await last.Value.DisposeAsync();
    }
}
