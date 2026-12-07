// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Storage.Tests.Contracts;

/// <summary>
/// What every <see cref="IStorageWriter"/> must do (D-11). Each provider derives one class per kind of root it writes. A test
/// writes below a folder of its own, so the tests of a root do not see each other.
/// </summary>
public abstract class StorageWriterContract
{
    private readonly string _folder = "write-" + Guid.NewGuid().ToString("N");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Gets the writer under test.</summary>
    protected abstract IStorageWriter Writer { get; }

    /// <summary>Gets the provider that reads what the writer wrote.</summary>
    protected abstract IStorageProvider Provider { get; }

    /// <summary>Gets a root that can be written. Skips the calling test when it is not available.</summary>
    /// <returns>The root.</returns>
    protected abstract StorageRoot GetWritableRoot();

    /// <summary>Gets a root that can be reached but not written. Skips the calling test when there is none.</summary>
    /// <returns>The root.</returns>
    protected abstract StorageRoot GetReadOnlyRoot();

    /// <summary>Gets a root that cannot be reached. Skips the calling test when there is none.</summary>
    /// <returns>The root.</returns>
    protected abstract StorageRoot GetUnreachableRoot();

    /// <summary>
    /// Verifies that a new file is written whole, with the missing folders on the way, and that nothing else is left beside
    /// it. The content is larger than one request of any provider.
    /// </summary>
    [Fact]
    public async Task WriteFileAsync_NewFile_CreatesTheFoldersAndStoresTheContent()
    {
        // Arrange
        var root = GetWritableRoot();
        var path = $"{_folder}/Film (2001)/Subtitles/Film (2001).hrv.srt";
        var content = new byte[3 * 1024 * 1024];
        Random.Shared.NextBytes(content);

        // Act
        var result = await Writer.WriteFileAsync(root, path, content, cancellationToken: Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        (await ReadAsync(root, path)).Should().Equal(content);
        (await NamesAsync(root, $"{_folder}/Film (2001)/Subtitles")).Should().Equal("Film (2001).hrv.srt");
    }

    /// <summary>Verifies that a file that is there stays as it is, unless the caller asks to replace it.</summary>
    [Fact]
    public async Task WriteFileAsync_FileIsThere_IsReplacedOnlyWhenAsked()
    {
        // Arrange
        var root = GetWritableRoot();
        var path = $"{_folder}/Čuvar šume.srt";
        (await Writer.WriteFileAsync(root, path, "first"u8.ToArray(), cancellationToken: Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var refused = await Writer.WriteFileAsync(root, path, "second"u8.ToArray(), cancellationToken: Cancel);
        var afterRefusal = await ReadAsync(root, path);
        var replaced = await Writer.WriteFileAsync(root, path, "third"u8.ToArray(), overwrite: true, Cancel);

        // Assert
        refused.Error.Should().Be(StorageErrors.AlreadyExists);
        afterRefusal.Should().Equal("first"u8.ToArray());
        replaced.IsSuccess.Should().BeTrue(replaced.IsFailure ? replaced.Error.Code : null);
        (await ReadAsync(root, path)).Should().Equal("third"u8.ToArray());
        (await NamesAsync(root, _folder)).Should().Equal("Čuvar šume.srt");
    }

    /// <summary>Verifies that a folder, and the root itself, are never written over.</summary>
    /// <param name="overwrite">Whether the caller asks to replace.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteFileAsync_TargetIsAFolder_IsNotAFile(bool overwrite)
    {
        // Arrange
        var root = GetWritableRoot();
        (await Writer.WriteFileAsync(root, $"{_folder}/Film/inside.srt", "x"u8.ToArray(), cancellationToken: Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var folder = await Writer.WriteFileAsync(root, $"{_folder}/Film", "y"u8.ToArray(), overwrite, Cancel);
        var rootItself = await Writer.WriteFileAsync(root, StoragePath.Root, "y"u8.ToArray(), overwrite, Cancel);

        // Assert
        folder.Error.Should().Be(StorageErrors.NotAFile);
        rootItself.Error.Should().Be(StorageErrors.NotAFile);
        (await NamesAsync(root, _folder)).Should().Equal("Film");
        (await NamesAsync(root, $"{_folder}/Film")).Should().Equal("inside.srt");
    }

    /// <summary>Verifies that a file on the way is not turned into a folder.</summary>
    [Fact]
    public async Task WriteFileAsync_FolderOnTheWayIsAFile_IsNotADirectory()
    {
        // Arrange
        var root = GetWritableRoot();
        (await Writer.WriteFileAsync(root, $"{_folder}/Subtitles", "a file"u8.ToArray(), cancellationToken: Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var direct = await Writer.WriteFileAsync(root, $"{_folder}/Subtitles/Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);
        var deeper = await Writer.WriteFileAsync(root, $"{_folder}/Subtitles/more/Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        direct.Error.Should().Be(StorageErrors.NotADirectory);
        deeper.Error.Should().Be(StorageErrors.NotADirectory);
        (await ReadAsync(root, $"{_folder}/Subtitles")).Should().Equal("a file"u8.ToArray());
    }

    /// <summary>Verifies that no path can leave the root.</summary>
    /// <param name="path">A path of the wrong form.</param>
    [Theory]
    [InlineData("../outside.srt")]
    [InlineData("a/../../outside.srt")]
    [InlineData("/outside.srt")]
    [InlineData("a//b.srt")]
    [InlineData("a\\..\\b.srt")]
    public async Task WriteFileAsync_InvalidPath_IsRefused(string path)
    {
        // Act
        var result = await Writer.WriteFileAsync(GetWritableRoot(), path, "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.PathInvalid);
    }

    /// <summary>Verifies that a name no file system can hold is a wrong path, not a failure of the storage.</summary>
    [Fact]
    public async Task WriteFileAsync_NameTooLongForTheFileSystem_IsPathInvalid()
    {
        // Arrange
        var root = GetWritableRoot();
        var path = $"{_folder}/Subtitles/Film.{new string('a', 600)}.srt";

        // Act
        var result = await Writer.WriteFileAsync(root, path, "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.PathInvalid);
    }

    /// <summary>Verifies that a root that cannot be reached is offline.</summary>
    [Fact]
    public async Task WriteFileAsync_UnreachableRoot_IsOffline()
    {
        // Act
        var result = await Writer.WriteFileAsync(GetUnreachableRoot(), "Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(result.Error).Should().BeTrue(result.Error.Code);
    }

    /// <summary>Verifies that a read-only root answers "not writable", with and without a new folder on the way.</summary>
    /// <param name="path">The file to write.</param>
    [Theory]
    [InlineData("new-file.srt")]
    [InlineData("new-folder/new-file.srt")]
    public async Task WriteFileAsync_ReadOnlyRoot_IsNotWritable(string path)
    {
        // Arrange
        var root = GetReadOnlyRoot();

        // Act
        var result = await Writer.WriteFileAsync(root, path, "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(StorageErrors.NotWritable);
        (await Provider.StatAsync(root, path, Cancel)).Error.Should().Be(StorageErrors.NotFound);
    }

    /// <summary>Gets the folder this test writes below.</summary>
    protected string Folder => _folder;

    private async Task<byte[]> ReadAsync(StorageRoot root, string path)
    {
        var opened = await Provider.OpenReadAsync(root, path, Cancel);
        opened.IsSuccess.Should().BeTrue(opened.IsFailure ? opened.Error.Code : null);
        await using var stream = opened.Value;
        using var content = new MemoryStream();
        await stream.CopyToAsync(content, Cancel);
        return content.ToArray();
    }

    private async Task<string[]> NamesAsync(StorageRoot root, string path)
    {
        var listed = await Provider.ListAsync(root, path, Cancel);
        listed.IsSuccess.Should().BeTrue(listed.IsFailure ? listed.Error.Code : null);
        return [.. listed.Value.Select(entry => entry.Name)];
    }
}
