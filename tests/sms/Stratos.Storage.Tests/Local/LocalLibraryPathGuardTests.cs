// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Libraries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;

namespace Stratos.Storage.Tests.Local;

/// <summary>
/// The traversal suite of LIB-02.2: <c>..</c> (plain and percent-encoded), symbolic links out of a library, prefix
/// tricks, device and UNC paths. Every test builds a real folder tree in the temp folder.
/// </summary>
/// <remarks>
/// The tree: <c>media/</c> is the root of library A, <c>other/</c> the root of library B, <c>secret/</c> belongs to no
/// library, <c>media-2/</c> shares a prefix with <c>media</c>.
/// </remarks>
public sealed class LocalLibraryPathGuardTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), $"stratos-guard-{Guid.NewGuid():N}");
    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly LocalLibraryPathGuard _guard;

    /// <summary>Builds the tree and the two libraries.</summary>
    public LocalLibraryPathGuardTests()
    {
        foreach (var folder in new[] { "media/movies", "other", "secret", "media-2" })
        {
            Directory.CreateDirectory(Path.Combine(_base, folder));
        }

        File.WriteAllText(Path.Combine(_base, "media", "movies", "film.mkv"), "film");
        File.WriteAllText(Path.Combine(_base, "other", "song.flac"), "song");
        File.WriteAllText(Path.Combine(_base, "secret", "server.key"), "key");
        File.WriteAllText(Path.Combine(_base, "media-2", "film.mkv"), "film");

        _libraries.ListAsync(Arg.Any<CancellationToken>()).Returns([Library("A", Media), Library("B", Path.Combine(_base, "other"))]);
        _guard = new LocalLibraryPathGuard(_libraries);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string Media => Path.Combine(_base, "media");

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_base))
        {
            Directory.Delete(_base, recursive: true);
        }
    }

    /// <summary>Verifies that a file inside a library root may be read.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_FileInRoot_ReturnsTrue()
    {
        // Act
        var allowed = await _guard.IsInsideLibraryAsync(Path.Combine(Media, "movies", "film.mkv"), Cancel);

        // Assert
        allowed.Should().BeTrue();
    }

    /// <summary>Verifies that traversal segments are refused before the file system is asked, also when they would land inside a root.</summary>
    /// <param name="relative">A path below the root of library A with traversal segments, '/'-separated.</param>
    [Theory]
    [InlineData("movies/../../secret/server.key")]
    [InlineData("movies/../movies/film.mkv")]
    [InlineData("movies/./film.mkv")]
    [InlineData("movies/%2e%2e/%2e%2e/secret/server.key")]
    [InlineData("movies/%2E%2E/%2e%2E/secret/server.key")]
    [InlineData("movies/.%2e/.%2e/secret/server.key")]
    public async Task IsInsideLibraryAsync_TraversalSegments_ReturnsFalse(string relative)
    {
        // Arrange
        var path = Media + "/" + relative;

        // Act
        var allowed = await _guard.IsInsideLibraryAsync(path, Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that a doubly encoded traversal is only a strange name, which does not exist, and so is refused.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_DoublyEncodedTraversal_ReturnsFalse()
    {
        // Act
        var allowed = await _guard.IsInsideLibraryAsync(Media + "/movies/%252e%252e/%252e%252e/secret/server.key", Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that a folder sharing the root's name as a prefix is not inside it.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_SiblingWithSharedPrefix_ReturnsFalse()
    {
        // Act
        var allowed = await _guard.IsInsideLibraryAsync(Path.Combine(_base, "media-2", "film.mkv"), Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that files outside every library, relative paths, and missing files are refused.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_OutsideRelativeOrMissing_ReturnsFalse()
    {
        // Act
        var outside = await _guard.IsInsideLibraryAsync(Path.Combine(_base, "secret", "server.key"), Cancel);
        var relative = await _guard.IsInsideLibraryAsync(Path.Combine("media", "movies", "film.mkv"), Cancel);
        var missing = await _guard.IsInsideLibraryAsync(Path.Combine(Media, "movies", "gone.mkv"), Cancel);
        var empty = await _guard.IsInsideLibraryAsync(string.Empty, Cancel);
        var control = await _guard.IsInsideLibraryAsync(Path.Combine(Media, "movies", "film\n.mkv"), Cancel);

        // Assert
        outside.Should().BeFalse();
        relative.Should().BeFalse();
        missing.Should().BeFalse();
        empty.Should().BeFalse();
        control.Should().BeFalse();
    }

    /// <summary>Verifies that a symbolic link inside a library that leads out of every library is refused (the escape case).</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_FileLinkOutOfLibraries_ReturnsFalse()
    {
        // Arrange
        var link = Path.Combine(Media, "movies", "innocent.mkv");
        if (!TryLink(() => File.CreateSymbolicLink(link, Path.Combine(_base, "secret", "server.key"))))
        {
            Assert.Skip("This system does not allow symbolic links for this account.");
        }

        // Act
        var allowed = await _guard.IsInsideLibraryAsync(link, Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that a linked folder leading out of every library is refused for every file below it, also through a relative link with '..'.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_FolderLinkOutOfLibraries_ReturnsFalse()
    {
        // Arrange
        var absolute = Path.Combine(Media, "extras");
        var relative = Path.Combine(Media, "movies", "up");
        if (!TryLink(() => Directory.CreateSymbolicLink(absolute, Path.Combine(_base, "secret")))
            || !TryLink(() => Directory.CreateSymbolicLink(relative, Path.Combine("..", "..", "secret"))))
        {
            Assert.Skip("This system does not allow symbolic links for this account.");
        }

        // Act
        var throughAbsolute = await _guard.IsInsideLibraryAsync(Path.Combine(absolute, "server.key"), Cancel);
        var throughRelative = await _guard.IsInsideLibraryAsync(Path.Combine(relative, "server.key"), Cancel);

        // Assert
        throughAbsolute.Should().BeFalse();
        throughRelative.Should().BeFalse();
    }

    /// <summary>Verifies that a link from one library into another library's root is allowed: both are library files.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_LinkIntoAnotherLibrary_ReturnsTrue()
    {
        // Arrange
        var link = Path.Combine(Media, "movies", "song.flac");
        if (!TryLink(() => File.CreateSymbolicLink(link, Path.Combine(_base, "other", "song.flac"))))
        {
            Assert.Skip("This system does not allow symbolic links for this account.");
        }

        // Act
        var allowed = await _guard.IsInsideLibraryAsync(link, Cancel);

        // Assert
        allowed.Should().BeTrue();
    }

    /// <summary>Verifies that a root that is itself a link (a mount point linked into place) still contains its files.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_RootIsALink_ReturnsTrueForFilesInIt()
    {
        // Arrange
        var linkedRoot = Path.Combine(_base, "linked-root");
        if (!TryLink(() => Directory.CreateSymbolicLink(linkedRoot, Media)))
        {
            Assert.Skip("This system does not allow symbolic links for this account.");
        }

        _libraries.ListAsync(Arg.Any<CancellationToken>()).Returns([Library("C", linkedRoot)]);

        // Act
        var throughLink = await _guard.IsInsideLibraryAsync(Path.Combine(linkedRoot, "movies", "film.mkv"), Cancel);
        var throughTarget = await _guard.IsInsideLibraryAsync(Path.Combine(Media, "movies", "film.mkv"), Cancel);

        // Assert
        throughLink.Should().BeTrue();
        throughTarget.Should().BeTrue();
    }

    /// <summary>Verifies that links that loop are refused instead of followed for ever.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_LinkLoop_ReturnsFalse()
    {
        // Arrange
        var first = Path.Combine(Media, "loop-a");
        var second = Path.Combine(Media, "loop-b");
        if (!TryLink(() => File.CreateSymbolicLink(first, second)) || !TryLink(() => File.CreateSymbolicLink(second, first)))
        {
            Assert.Skip("This system does not allow symbolic links for this account.");
        }

        // Act
        var allowed = await _guard.IsInsideLibraryAsync(first, Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that UNC and device paths are refused when they are not inside a configured root (on Unix they are not even absolute).</summary>
    /// <param name="path">A UNC or Windows device path.</param>
    [Theory]
    [InlineData(@"\\attacker\share\film.mkv")]
    [InlineData(@"\\?\C:\Windows\win.ini")]
    [InlineData(@"\\.\C:\Windows\win.ini")]
    [InlineData(@"\\localhost\C$\Windows\win.ini")]
    public async Task IsInsideLibraryAsync_UncOrDevicePath_ReturnsFalse(string path)
    {
        // Act
        var allowed = await _guard.IsInsideLibraryAsync(path, Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    /// <summary>Verifies that SMB roots never make a local path pass.</summary>
    [Fact]
    public async Task IsInsideLibraryAsync_OnlySmbRoots_ReturnsFalse()
    {
        // Arrange
        var smbRoot = LibraryRoot.Create(Guid.NewGuid(), StorageKind.Smb, "smb://nas/media").Value;
        var library = Stratos.Core.Libraries.Library.Create(Guid.NewGuid(), "S", MediaType.Video, [smbRoot], "video", DateTimeOffset.UnixEpoch, content: LibraryContent.Films).Value;
        _libraries.ListAsync(Arg.Any<CancellationToken>()).Returns([library]);

        // Act
        var allowed = await _guard.IsInsideLibraryAsync(Path.Combine(Media, "movies", "film.mkv"), Cancel);

        // Assert
        allowed.Should().BeFalse();
    }

    private static Library Library(string name, string root) => Stratos.Core.Libraries.Library.Create(
        Guid.NewGuid(),
        name,
        MediaType.Video,
        [LibraryRoot.Create(Guid.NewGuid(), StorageKind.Local, root).Value],
        "video",
        DateTimeOffset.UnixEpoch,
        content: LibraryContent.Films).Value;

    private static bool TryLink(Action create)
    {
        try
        {
            create();
            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
