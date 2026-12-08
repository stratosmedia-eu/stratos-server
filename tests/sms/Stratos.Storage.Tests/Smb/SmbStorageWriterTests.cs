// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using Stratos.Core.Storage;
using Stratos.Storage.Smb;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>
/// The SMB provider against the writer contract, on the Samba server: the <c>scratch</c> share is written with a user, the
/// <c>guest</c> share is read-only.
/// </summary>
/// <param name="samba">The server shared by the test assembly.</param>
public sealed class SmbStorageWriterTests(SambaFixture samba) : StorageWriterContract
{
    /// <inheritdoc/>
    protected override IStorageWriter Writer => samba.Provider;

    /// <inheritdoc/>
    protected override IStorageProvider Provider => samba.Provider;

    /// <inheritdoc/>
    protected override StorageRoot GetWritableRoot() => samba.GetRoot("scratch", samba.GetCredentials());

    /// <inheritdoc/>
    protected override StorageRoot GetReadOnlyRoot() => samba.GetRoot("guest");

    /// <inheritdoc/>
    protected override StorageRoot GetUnreachableRoot() => samba.GetRoot("scratch/no-such-folder", samba.GetCredentials());

    /// <summary>Verifies that a root below a share is written below its folder.</summary>
    [Fact]
    public async Task WriteFileAsync_RootInAFolderOfTheShare_WritesBelowIt()
    {
        // Arrange
        var cancel = TestContext.Current.CancellationToken;
        var share = GetWritableRoot();
        (await Writer.WriteFileAsync(share, $"{Folder}/library/placeholder.txt", "x"u8.ToArray(), cancellationToken: cancel)).IsSuccess.Should().BeTrue();
        var library = samba.GetRoot($"scratch/{Folder}/library", samba.GetCredentials());

        // Act
        var result = await Writer.WriteFileAsync(library, "Film/Film.srt", "text"u8.ToArray(), cancellationToken: cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        (await Provider.StatAsync(share, $"{Folder}/library/Film/Film.srt", cancel)).Value.Size.Should().Be(4);
    }

    /// <summary>
    /// Verifies that a sharing violation is told from a missing permission: it is "in use" and can be tried again, where the
    /// others are "not writable".
    /// </summary>
    /// <param name="status">What the server answered.</param>
    /// <param name="code">The code of the error.</param>
    [Theory]
    [InlineData(NTStatus.STATUS_SHARING_VIOLATION, "storage.inUse")]
    [InlineData(NTStatus.STATUS_ACCESS_DENIED, "storage.notWritable")]
    [InlineData(NTStatus.STATUS_MEDIA_WRITE_PROTECTED, "storage.notWritable")]
    public void KnownWriteError_Status_SeparatesSharingFromPermission(NTStatus status, string code) =>
        SmbStorageProvider.KnownWriteError(status)!.Code.Should().Be(code);

    /// <summary>
    /// Verifies that a file another program holds open, with no sharing, is found by the check before the upload: it is "already
    /// there" and no temporary file is left.
    /// </summary>
    [Fact]
    public async Task WriteFileAsync_ExistingFileIsHeldOpen_IsAlreadyThere()
    {
        // Arrange
        var cancel = TestContext.Current.CancellationToken;
        var root = GetWritableRoot();
        var path = $"{Folder}/Held.srt";
        (await Writer.WriteFileAsync(root, path, "first"u8.ToArray(), cancellationToken: cancel)).IsSuccess.Should().BeTrue();
        using var hold = samba.HoldFileOnScratch(path);

        // Act
        var kept = await Writer.WriteFileAsync(root, path, "second"u8.ToArray(), cancellationToken: cancel);

        // Assert
        kept.Error.Should().Be(StorageErrors.AlreadyExists);
        (await Provider.ListAsync(root, Folder, cancel)).Value.Select(entry => entry.Name).Should().Equal("Held.srt");
    }

    /// <summary>
    /// Verifies that a connection the server dropped while it sat in the pool does not fail a write: it is not repeated after
    /// the fact, so the write goes over a new connection from the start.
    /// </summary>
    [Fact]
    public async Task WriteFileAsync_ServerClosedThePooledConnection_Writes()
    {
        // Arrange
        var cancel = TestContext.Current.CancellationToken;
        // Disconnect only the clients of this test's share. The quiet watcher uses the shared scratch service.
        var root = samba.GetRoot(SambaFixture.ReconnectShare, samba.GetCredentials());
        (await Writer.WriteFileAsync(root, $"{Folder}/One.srt", "1"u8.ToArray(), cancellationToken: cancel)).IsSuccess.Should().BeTrue();
        await samba.CloseConnectionsAsync(SambaFixture.ReconnectShare, cancel);

        // Act
        var result = await Writer.WriteFileAsync(root, $"{Folder}/Two.srt", "2"u8.ToArray(), cancellationToken: cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        (await Provider.ListAsync(root, Folder, cancel)).Value.Select(entry => entry.Name).Should().Equal("One.srt", "Two.srt");
    }
}
