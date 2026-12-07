// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;
using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Local;

/// <summary>
/// The local provider against the common contract, plus what only a local file system has: mounts that
/// are missing, symbolic links, and exact modification times.
/// </summary>
/// <param name="fixture">The seeded folder of this test class.</param>
public sealed class LocalStorageProviderTests(LocalStorageFixture fixture)
    : SeededStorageProviderContract(fixture), IClassFixture<LocalStorageFixture>
{
    private readonly LocalStorageFixture _fixture = fixture;

    /// <summary>Verifies that the provider reports the modification time of the file system, in UTC.</summary>
    [Fact]
    public async Task StatAsync_File_ReturnsTheModificationTimeOfTheFileSystem()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        var modifiedAt = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);
        File.WriteAllText(Path.Combine(directory, "film.mkv"), "content");
        File.SetLastWriteTimeUtc(Path.Combine(directory, "film.mkv"), modifiedAt.UtcDateTime);

        // Act
        var result = await Provider.StatAsync(new(StorageKind.Local, directory), "film.mkv", cancellationToken);

        // Assert
        result.Value.Should().Be(new StorageEntry("film.mkv", IsDirectory: false, Size: 7, modifiedAt));
    }

    /// <summary>
    /// Verifies that a percent-encoded or backslash traversal is not decoded into one (LIB-02): <c>%2e%2e</c> is an ordinary,
    /// non-existent name, and a backslash path is refused as invalid, so a file next to the root is never reached.
    /// </summary>
    /// <param name="path">The path as a hostile client would send it.</param>
    [Theory]
    [InlineData("%2e%2e/outside.txt")]
    [InlineData("%2E%2E/outside.txt")]
    [InlineData("..%2foutside.txt")]
    [InlineData("%2e%2e%2foutside.txt")]
    [InlineData("..\\outside.txt")]
    public async Task OpenReadAsync_EncodedTraversal_NeverReachesAFileOutsideTheRoot(string path)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var parent = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(parent, "outside.txt"), "secret");
        var rootFolder = Path.Combine(parent, "root");
        Directory.CreateDirectory(rootFolder);
        var root = new StorageRoot(StorageKind.Local, rootFolder);

        // Act
        var result = await Provider.OpenReadAsync(root, path, cancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    /// <summary>Verifies that a root whose folder disappears between two calls turns offline instead of empty.</summary>
    [Fact]
    public async Task ListAsync_RootFolderRemoved_ReturnsOfflineNotEmpty()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(directory, "film.mkv"), "content");
        var root = new StorageRoot(StorageKind.Local, directory);
        var before = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);

        // Act
        Directory.Delete(directory, recursive: true);
        var after = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var open = await Provider.OpenReadAsync(root, "film.mkv", cancellationToken);

        // Assert
        before.Value.Should().ContainSingle();
        StorageErrors.IsOffline(after.Error).Should().BeTrue();
        StorageErrors.IsOffline(open.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a location that is not an absolute path on this server is offline, not an exception.</summary>
    /// <param name="location">A relative path, a drive-relative path, and no path at all.</param>
    [Theory]
    [InlineData("media/movies")]
    [InlineData("C:movies")]
    [InlineData("")]
    public async Task StatAsync_LocationIsNotAnAbsolutePath_ReturnsOffline(string location)
    {
        // Arrange
        var root = new StorageRoot(StorageKind.Local, location);

        // Act
        var result = await Provider.StatAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        StorageErrors.IsOffline(result.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a location with a trailing separator reads the same folder.</summary>
    [Fact]
    public async Task ListAsync_LocationWithTrailingSeparator_ReadsTheSameRoot()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = new StorageRoot(StorageKind.Local, _fixture.RootDirectory + Path.DirectorySeparatorChar);

        // Act
        var result = await Provider.ListAsync(root, "music", cancellationToken);

        // Assert
        result.Value.Should().ContainSingle().Which.Path.Should().Be(SeededTree.TinyFile);
    }

    /// <summary>
    /// Verifies that a link whose target lies inside the root is reported as its target: a linked file with the target's
    /// size, a linked folder as a folder.
    /// </summary>
    [Fact]
    public async Task ListAsync_SymbolicLinksInsideTheRoot_AreReportedAsTheirTargets()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        var filmSize = SeededTree.Files[SeededTree.Film];
        var seeded = Path.Combine(directory, "seeded");
        SeededTree.WriteTo(seeded);
        File.CreateSymbolicLink(Path.Combine(directory, "film-link.mkv"), Path.Combine(seeded, SeededTree.Film));
        Directory.CreateSymbolicLink(Path.Combine(directory, "music-link"), Path.Combine("seeded", "music"));
        var root = new StorageRoot(StorageKind.Local, directory);

        // Act
        var listing = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var stat = await Provider.StatAsync(root, "film-link.mkv", cancellationToken);
        var throughLink = await Provider.ListAsync(root, "music-link", cancellationToken);
        await using var stream = (await Provider.OpenReadAsync(root, "film-link.mkv", cancellationToken)).Value;

        // Assert
        listing.Value.Select(entry => (entry.Path, entry.IsDirectory, entry.Size)).Should().Equal(
            ("film-link.mkv", false, filmSize),
            ("music-link", true, 0L),
            ("seeded", true, 0L));
        stat.Value.Should().Be(listing.Value[0]);
        throughLink.Value.Should().ContainSingle().Which.Path.Should().Be("music-link/track 01.flac");
        stream.Length.Should().Be(filmSize);
    }

    /// <summary>
    /// Verifies that a link out of the root (SEC-R5, H1) is never followed: a linked file, a linked folder, and a file below a
    /// linked folder are left out of a listing and "not found" by themselves, and their contents are never read.
    /// </summary>
    [Fact]
    public async Task ListAsync_SymbolicLinksOutOfTheRoot_AreNeverFollowed()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        var outside = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(outside, "secret.key"), "not for clients");
        Directory.CreateDirectory(Path.Combine(directory, "Gamma"));
        File.WriteAllText(Path.Combine(directory, "Gamma", "Gamma.mkv"), "film");
        File.CreateSymbolicLink(Path.Combine(directory, "Gamma", "Gamma.en.srt"), Path.Combine(outside, "secret.key"));
        Directory.CreateSymbolicLink(Path.Combine(directory, "elsewhere"), outside);

        // A link inside the root that leads to a link out of it.
        File.CreateSymbolicLink(Path.Combine(directory, "relay.srt"), Path.Combine("Gamma", "Gamma.en.srt"));
        var root = new StorageRoot(StorageKind.Local, directory);

        // Act
        var listing = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var gamma = await Provider.ListAsync(root, "Gamma", cancellationToken);
        var stat = await Provider.StatAsync(root, "Gamma/Gamma.en.srt", cancellationToken);
        var open = await Provider.OpenReadAsync(root, "Gamma/Gamma.en.srt", cancellationToken);
        var relayed = await Provider.OpenReadAsync(root, "relay.srt", cancellationToken);
        var throughFolder = await Provider.OpenReadAsync(root, "elsewhere/secret.key", cancellationToken);
        var folder = await Provider.ListAsync(root, "elsewhere", cancellationToken);
        var finalPath = LocalStorageProvider.GetFinalPath(root, "Gamma/Gamma.en.srt");

        // Assert
        listing.Value.Select(entry => entry.Name).Should().Equal("Gamma");
        gamma.Value.Select(entry => entry.Name).Should().Equal("Gamma.mkv");
        stat.Error.Should().Be(StorageErrors.NotFound);
        open.Error.Should().Be(StorageErrors.NotFound);
        relayed.Error.Should().Be(StorageErrors.NotFound);
        throughFolder.Error.Should().Be(StorageErrors.NotFound);
        folder.Error.Should().Be(StorageErrors.NotFound);
        finalPath.Error.Should().Be(StorageErrors.NotFound);
    }

    /// <summary>
    /// Verifies that a <c>..</c> in a link's target goes up from where the link before it leads, as the kernel does (SEC-06):
    /// <c>a.mkv -> evil/../file</c> with <c>evil</c> a link out of the root is the file outside, never a decoy <c>file</c> in
    /// the root, so it is left out and not found.
    /// </summary>
    [Fact]
    public async Task OpenReadAsync_DotDotAfterALinkInTheTarget_IsResolvedLikeTheKernel()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        var outside = _fixture.CreateDirectory();
        Directory.CreateDirectory(Path.Combine(outside, "sub"));
        File.WriteAllText(Path.Combine(outside, "file"), "not for clients");
        File.WriteAllText(Path.Combine(directory, "file"), "decoy");
        Directory.CreateSymbolicLink(Path.Combine(directory, "evil"), Path.Combine(outside, "sub"));
        File.CreateSymbolicLink(Path.Combine(directory, "a.mkv"), "evil/../file");
        var root = new StorageRoot(StorageKind.Local, directory);

        // Act
        var listing = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var stat = await Provider.StatAsync(root, "a.mkv", cancellationToken);
        var open = await Provider.OpenReadAsync(root, "a.mkv", cancellationToken);
        var finalPath = LocalStorageProvider.GetFinalPath(root, "a.mkv");

        // Assert
        listing.Value.Select(entry => entry.Name).Should().Equal("file");
        stat.Error.Should().Be(StorageErrors.NotFound);
        open.Error.Should().Be(StorageErrors.NotFound);
        finalPath.Error.Should().Be(StorageErrors.NotFound);
    }

    /// <summary>Verifies that a root whose location is itself a link reads normally, and its final path is where the link leads.</summary>
    [Fact]
    public async Task OpenReadAsync_RootLocationIsALink_ReadsThroughIt()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var real = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(real, "film.mkv"), "content");
        var linked = Path.Combine(_fixture.CreateDirectory(), "media");
        Directory.CreateSymbolicLink(linked, real);
        var root = new StorageRoot(StorageKind.Local, linked);

        // Act
        var listing = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var finalPath = LocalStorageProvider.GetFinalPath(root, "film.mkv");
        await using var stream = (await Provider.OpenReadAsync(root, "film.mkv", cancellationToken)).Value;

        // Assert
        listing.Value.Select(entry => entry.Name).Should().Equal("film.mkv");
        finalPath.Value.Should().Be(Path.Combine(real, "film.mkv"));
        stream.Length.Should().Be(7);
    }

    /// <summary>Verifies that a link that points nowhere is left out of a listing and is "not found" by itself.</summary>
    [Fact]
    public async Task ListAsync_BrokenSymbolicLink_IsNotReported()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(directory, "real.mkv"), "content");
        File.CreateSymbolicLink(Path.Combine(directory, "broken.mkv"), Path.Combine(directory, "gone.mkv"));
        var root = new StorageRoot(StorageKind.Local, directory);

        // Act
        var listing = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var stat = await Provider.StatAsync(root, "broken.mkv", cancellationToken);
        var open = await Provider.OpenReadAsync(root, "broken.mkv", cancellationToken);

        // Assert
        listing.Value.Select(entry => entry.Name).Should().Equal("real.mkv");
        stat.Error.Should().Be(StorageErrors.NotFound);
        open.Error.Should().Be(StorageErrors.NotFound);
    }

    /// <summary>Verifies that a file whose name holds a backslash is left out, because no valid path could name it.</summary>
    [Fact]
    public async Task ListAsync_NameWithBackslash_IsNotReported()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A backslash separates folders on Windows, so no file name contains one.");
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        File.WriteAllText(Path.Combine(directory, "real.mkv"), "content");
        File.WriteAllText(Path.Combine(directory, @"back\slash.mkv"), "content");

        // Act
        var listing = await Provider.ListAsync(new(StorageKind.Local, directory), StoragePath.Root, cancellationToken);

        // Assert
        listing.Value.Select(entry => entry.Name).Should().Equal("real.mkv");
    }

    /// <summary>Verifies that a file that is still being written can be opened and read.</summary>
    [Fact]
    public async Task OpenReadAsync_FileOpenForWriting_CanStillBeRead()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = _fixture.CreateDirectory();
        var path = Path.Combine(directory, "copying.mkv");
        await using var writer = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await writer.WriteAsync(new byte[] { 1, 2, 3 }, cancellationToken);
        await writer.FlushAsync(cancellationToken);

        // Act
        var result = await Provider.OpenReadAsync(new(StorageKind.Local, directory), "copying.mkv", cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await using var stream = result.Value;
        stream.ReadByte().Should().Be(1);
    }
}
