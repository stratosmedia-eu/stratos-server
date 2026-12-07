// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Server;
using Stratos.Storage.Local;

namespace Stratos.Storage.Tests.Local;

/// <summary>Tests the folder picker's listing of the server's folders (LIB-02.3).</summary>
public sealed class LocalDirectoryBrowserTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), $"stratos-browse-{Guid.NewGuid():N}");
    private readonly LocalDirectoryBrowser _browser = new([new LocalStorageProvider()]);

    /// <summary>Builds a folder with two subfolders and a file.</summary>
    public LocalDirectoryBrowserTests()
    {
        Directory.CreateDirectory(Path.Combine(_base, "movies"));
        Directory.CreateDirectory(Path.Combine(_base, "Anime"));
        File.WriteAllText(Path.Combine(_base, "notes.txt"), "not a folder");
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_base))
        {
            foreach (var directory in Directory.EnumerateDirectories(_base))
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            Directory.Delete(_base, recursive: true);
        }
    }

    /// <summary>Verifies that only folders are listed, by name without case, with full paths and the parent.</summary>
    [Fact]
    public async Task ListAsync_Folder_ReturnsSubfoldersOnly()
    {
        // Act
        var result = await _browser.ListAsync(_base + Path.DirectorySeparatorChar, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Path.Should().Be(_base);
        result.Value.Directories.Should().Equal(
            new DirectoryEntryDto("Anime", Path.Combine(_base, "Anime")),
            new DirectoryEntryDto("movies", Path.Combine(_base, "movies")));
        result.Value.Parent.Should().Be(Path.GetDirectoryName(_base));
    }

    /// <summary>Verifies that no path lists the top of the file system (Unix: '/', without a parent).</summary>
    [Fact]
    public async Task ListAsync_NoPath_ListsTheTop()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("On Windows the top is the list of drives.");
        }

        // Act
        var result = await _browser.ListAsync(null, Cancel);

        // Assert
        result.Value.Path.Should().Be("/");
        result.Value.Parent.Should().BeNull();
        result.Value.Directories.Should().Contain(entry => entry.Path == "/tmp" || entry.Path == "/usr");
    }

    /// <summary>Verifies that relative, traversing, and foreign paths are refused as invalid locations.</summary>
    /// <param name="path">A path the browser must refuse.</param>
    [Theory]
    [InlineData("relative/folder")]
    [InlineData("/tmp/../etc")]
    [InlineData("/tmp/%2e%2e/etc")]
    [InlineData(@"\\server\share\..\x")]
    public async Task ListAsync_InvalidPath_ReturnsRootLocationInvalid(string path)
    {
        // Act
        var result = await _browser.ListAsync(path, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().BeOneOf(LibraryErrors.RootLocationInvalid(StorageKind.Local).Code, StorageErrors.NotFound.Code);
    }

    /// <summary>Verifies that a missing folder is not found and that a file is not a folder.</summary>
    [Fact]
    public async Task ListAsync_MissingFolderOrFile_ReturnsNotFoundOrNotADirectory()
    {
        // Act
        var missing = await _browser.ListAsync(Path.Combine(_base, "gone"), Cancel);
        var file = await _browser.ListAsync(Path.Combine(_base, "notes.txt"), Cancel);

        // Assert
        missing.Error.Should().Be(StorageErrors.NotFound);
        file.Error.Should().Be(StorageErrors.NotADirectory);
    }

    /// <summary>Verifies that a folder the server's account may not read is a 403-kind answer, not a server error.</summary>
    [Fact]
    public async Task ListAsync_UnreadableFolder_ReturnsFolderAccessDenied()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            Assert.Skip("Needs Unix permissions and an account that is not root.");
            return;
        }

        // Arrange
        var locked = Path.Combine(_base, "locked");
        Directory.CreateDirectory(locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);

        // Act
        var result = await _browser.ListAsync(locked, Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.FolderAccessDenied);
    }
}
