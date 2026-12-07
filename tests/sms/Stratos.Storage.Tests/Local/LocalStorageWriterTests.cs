// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Local;

/// <summary>The local provider against the writer contract, and what only a local disk has: links and permissions.</summary>
public sealed class LocalStorageWriterTests : StorageWriterContract, IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("stratos-writer-tests-").FullName;
    private readonly LocalStorageProvider _provider = new();
    private string? _locked;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    protected override IStorageWriter Writer => _provider;

    /// <inheritdoc/>
    protected override IStorageProvider Provider => _provider;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_locked is not null && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.Delete(_base, recursive: true);
    }

    /// <inheritdoc/>
    protected override StorageRoot GetWritableRoot() => RootAt("media");

    /// <inheritdoc/>
    protected override StorageRoot GetReadOnlyRoot()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.UserName == "root", "Needs folder permissions that bind the test account.");
        var root = RootAt("locked");
        if (!OperatingSystem.IsWindows())
        {
            _locked = root.Location;
            File.SetUnixFileMode(_locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        return root;
    }

    /// <inheritdoc/>
    protected override StorageRoot GetUnreachableRoot() => new(StorageKind.Local, Path.Combine(_base, "not-mounted"));

    /// <summary>Verifies that a linked folder that leads out of the root takes no write, and nothing appears behind it.</summary>
    [Fact]
    public async Task WriteFileAsync_LinkedFolderLeadsOutOfTheRoot_WritesNothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");

        // Arrange
        var root = GetWritableRoot();
        var outside = Directory.CreateDirectory(Path.Combine(_base, "outside")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(root.Location, "escape"), outside);
        Directory.CreateSymbolicLink(Path.Combine(root.Location, "nowhere"), Path.Combine(_base, "missing"));

        // Act
        var escaped = await _provider.WriteFileAsync(root, "escape/Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);
        var deeper = await _provider.WriteFileAsync(root, "escape/Subtitles/Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);
        var dangling = await _provider.WriteFileAsync(root, "nowhere/Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);

        // Assert
        escaped.Error.Should().Be(StorageErrors.NotFound);
        deeper.Error.Should().Be(StorageErrors.NotFound);
        dangling.Error.Should().Be(StorageErrors.NotFound);
        Directory.EnumerateFileSystemEntries(outside).Should().BeEmpty();
        Directory.Exists(Path.Combine(_base, "missing")).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a link at the target's own name is never written through: without overwriting it stays, with
    /// overwriting the link is replaced and the file it pointed to stays as it was.
    /// </summary>
    [Fact]
    public async Task WriteFileAsync_TargetIsALink_NeverWritesThroughIt()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");

        // Arrange
        var root = GetWritableRoot();
        var outside = Path.Combine(_base, "secret.txt");
        await File.WriteAllTextAsync(outside, "keep me", Cancel);
        var link = Path.Combine(root.Location, "Film.srt");
        File.CreateSymbolicLink(link, outside);

        // Act
        var refused = await _provider.WriteFileAsync(root, "Film.srt", "x"u8.ToArray(), cancellationToken: Cancel);
        var replaced = await _provider.WriteFileAsync(root, "Film.srt", "new"u8.ToArray(), overwrite: true, Cancel);

        // Assert
        refused.Error.Should().Be(StorageErrors.AlreadyExists);
        replaced.IsSuccess.Should().BeTrue();
        new FileInfo(link).LinkTarget.Should().BeNull();
        (await File.ReadAllTextAsync(link, Cancel)).Should().Be("new");
        (await File.ReadAllTextAsync(outside, Cancel)).Should().Be("keep me");
    }

    /// <summary>Verifies that a sharing or lock violation of Windows is told from a missing permission.</summary>
    /// <param name="hResult">The error code of the exception.</param>
    /// <param name="expected">Whether it is an "in use" error.</param>
    [Theory]
    [InlineData(unchecked((int)0x80070020), true)]
    [InlineData(unchecked((int)0x80070021), true)]
    [InlineData(unchecked((int)0x80070013), false)]
    public void IsInUse_ErrorCode_SeparatesSharingFromPermission(int hResult, bool expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The codes are those of Windows.");

        // Act
        var inUse = LocalStorageProvider.IsInUse(new IOException("locked", hResult));

        // Assert
        inUse.Should().Be(expected);
    }

    private StorageRoot RootAt(string name) => new(StorageKind.Local, Directory.CreateDirectory(Path.Combine(_base, name)).FullName);
}
