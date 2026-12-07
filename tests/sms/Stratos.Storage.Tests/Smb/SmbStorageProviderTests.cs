// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>The SMB provider against the common contract, on a share that needs no logon (guest access).</summary>
/// <param name="share">The guest share of the Samba server.</param>
public sealed class SmbGuestShareTests(SambaGuestShare share)
    : SeededStorageProviderContract(share), IClassFixture<SambaGuestShare>;

/// <summary>The SMB provider against the common contract, on a share that needs a user name and password.</summary>
/// <param name="share">The private share of the Samba server.</param>
public sealed class SmbPrivateShareTests(SambaPrivateShare share)
    : SeededStorageProviderContract(share), IClassFixture<SambaPrivateShare>;

/// <summary>The SMB location rules on the guest share of the Samba server.</summary>
/// <param name="share">The guest share of the Samba server.</param>
public sealed class SmbGuestShareRootTests(SambaGuestShare share)
    : SmbRootContract(share), IClassFixture<SambaGuestShare>;

/// <summary>Logon, encryption, and connection reuse against the Samba server.</summary>
/// <param name="samba">The server shared by the test assembly.</param>
public sealed class SmbLogonTests(SambaFixture samba)
{
    /// <summary>Verifies that a wrong password is "credentials rejected", which callers treat like offline: nothing is known about the files.</summary>
    [Fact]
    public async Task ListAsync_WrongPassword_ReturnsCredentialsRejected()
    {
        // Arrange
        var root = samba.GetRoot("private", new StorageCredentials(SambaFixture.UserName, "not-the-password"));

        // Act
        var result = await samba.Provider.ListAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(StorageErrors.CredentialsRejected);
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
        result.Error.Message.Should().NotContain("not-the-password");
    }

    /// <summary>Verifies that a share that wants a user refuses a root without credentials with "credentials rejected".</summary>
    [Fact]
    public async Task ListAsync_GuestOnAPrivateShare_ReturnsCredentialsRejected()
    {
        // Arrange
        var root = samba.GetRoot("private");

        // Act
        var result = await samba.Provider.ListAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(StorageErrors.CredentialsRejected);
    }

    /// <summary>Verifies that a share that requires SMB3 encryption can be read like any other.</summary>
    [Fact]
    public async Task OpenReadAsync_ShareRequiresEncryption_ReturnsTheContent()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("encrypted", samba.GetCredentials());

        // Act
        var result = await samba.Provider.OpenReadAsync(root, SeededTree.Film, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await using var stream = result.Value;
        using var content = new MemoryStream();
        await stream.CopyToAsync(content, cancellationToken);
        content.ToArray().Should().Equal(SeededTree.GetContent(SeededTree.Film));
    }

    /// <summary>Verifies that the share is read-only for the provider's purposes: nothing in its interface can change a file.</summary>
    [Fact]
    public async Task OpenReadAsync_Stream_CannotWrite()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("guest");
        await using var stream = (await samba.Provider.OpenReadAsync(root, SeededTree.TinyFile, cancellationToken)).Value;

        // Act
        var write = () => stream.Write([1], 0, 1);
        var setLength = () => stream.SetLength(0);

        // Assert
        write.Should().Throw<NotSupportedException>();
        setLength.Should().Throw<NotSupportedException>();
    }

    /// <summary>Verifies that a stream that was read to the end and disposed gives its connection back, so many files in a row do not exhaust the pool.</summary>
    [Fact]
    public async Task OpenReadAsync_ManyFilesInARow_ReusesConnections()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("guest");
        var sizes = new List<long>();

        // Act: more opens than the pool allows connections at once.
        for (var index = 0; index < 40; index++)
        {
            await using var stream = (await samba.Provider.OpenReadAsync(root, SeededTree.HiddenFile, cancellationToken)).Value;
            using var content = new MemoryStream();
            await stream.CopyToAsync(content, cancellationToken);
            sizes.Add(content.Length);
        }

        // Assert
        sizes.Should().OnlyContain(size => size == SeededTree.Files[SeededTree.HiddenFile]);
    }

    /// <summary>
    /// Verifies that a pooled connection the server has closed in the meantime is replaced without the
    /// caller noticing: the NAS restarted its SMB service, the next scan just works.
    /// </summary>
    [Fact]
    public async Task StatAsync_ServerClosedTheIdleConnection_ReconnectsAndSucceeds()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("encrypted", samba.GetCredentials());
        var before = await samba.Provider.StatAsync(root, SeededTree.Film, cancellationToken);
        await samba.CloseConnectionsAsync("encrypted", cancellationToken);

        // Act
        var after = await samba.Provider.StatAsync(root, SeededTree.Film, cancellationToken);
        var list = await samba.Provider.ListAsync(root, "movies", cancellationToken);

        // Assert
        before.IsSuccess.Should().BeTrue();
        after.Should().Be(before);
        list.IsSuccess.Should().BeTrue();
    }

    /// <summary>
    /// Verifies that a stream whose connection the server closed fails its next request with an I/O error
    /// (an infrastructure failure, not a result), and that the provider works again right after.
    /// </summary>
    [Fact]
    public async Task ReadAsync_ServerClosedTheConnectionOfAnOpenStream_ThrowsIOException()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = samba.GetRoot("encrypted", samba.GetCredentials());
        await using var stream = (await samba.Provider.OpenReadAsync(root, SeededTree.Film, cancellationToken)).Value;
        var buffer = new byte[1024];
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        await samba.CloseConnectionsAsync("encrypted", cancellationToken);

        // Act: far outside what the stream has read ahead, so it has to ask the server.
        stream.Seek(-2048, SeekOrigin.End);
        var read = async () => await stream.ReadExactlyAsync(buffer, cancellationToken);

        // Assert
        await read.Should().ThrowAsync<IOException>();
        (await samba.Provider.StatAsync(root, SeededTree.Film, cancellationToken)).IsSuccess.Should().BeTrue();
    }
}
