// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Tests.Contracts;

/// <summary>
/// What every <see cref="IStorageProvider"/> must do, whatever the root holds: these tests find their
/// files by listing, so they also run against a real share with unknown content. A provider's test class
/// derives from this suite, or from <see cref="SeededStorageProviderContract"/> when it can seed the root.
/// </summary>
/// <param name="fixture">The provider under test and its roots.</param>
public abstract class StorageProviderContract(StorageContractFixture fixture)
{
    /// <summary>How many folders <see cref="FindFileAsync"/> lists before it gives up.</summary>
    private const int MaxDirectoriesSearched = 50;

    private static readonly DateTimeOffset _earliestPlausibleChange = new(1990, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the provider under test.</summary>
    protected IStorageProvider Provider => fixture.Provider;

    /// <summary>Gets paths that are not relative paths of a root (<see cref="StoragePath"/>).</summary>
    public static TheoryData<string> InvalidPaths =>
    [
        "..",
        "a/../b",
        "../outside",
        ".",
        "a/./b",
        "/absolute",
        "trailing/",
        "double//slash",
        @"back\slash",
        "line\nbreak",
    ];

    /// <summary>Verifies that the root lists entries with valid paths, ordered by name, each name once.</summary>
    [Fact]
    public async Task ListAsync_Root_ReturnsOrderedEntriesWithValidPaths()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();

        // Act
        var result = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var entries = result.Value;
        entries.Should().NotBeEmpty("the fixture's root holds at least one file");
        entries.Should().OnlyContain(entry => StoragePath.IsValid(entry.Path) && entry.Path == entry.Name);
        entries.Select(entry => entry.Name).Should().BeInAscendingOrder(StringComparer.Ordinal).And.OnlyHaveUniqueItems();
        entries.Should().OnlyContain(entry => entry.IsDirectory ? entry.Size == 0 : entry.Size >= 0);
    }

    /// <summary>Verifies that modification times are UTC and plausible, so a wrong epoch or time zone shows.</summary>
    [Fact]
    public async Task ListAsync_Root_ReportsPlausibleUtcModificationTimes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var latest = TimeProvider.System.GetUtcNow().AddDays(1);

        // Act
        var result = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);

        // Assert
        result.Value.Should().OnlyContain(entry =>
            entry.ModifiedAt.Offset == TimeSpan.Zero && entry.ModifiedAt > _earliestPlausibleChange && entry.ModifiedAt < latest);
    }

    /// <summary>Verifies that a child of a folder is listed with the folder's path in front of its name.</summary>
    [Fact]
    public async Task ListAsync_Subdirectory_ReturnsPathsBelowIt()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 1, cancellationToken);
        var directory = file.Path[..^file.Name.Length].TrimEnd(StoragePath.Separator);

        // Act
        var result = await Provider.ListAsync(root, directory, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain(file);
        result.Value.Should().OnlyContain(entry => entry.Path == StoragePath.Combine(directory, entry.Name));
    }

    /// <summary>Verifies that stat and listing agree on every entry of the root.</summary>
    [Fact]
    public async Task StatAsync_ListedEntries_ReturnsTheSameEntries()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var listed = (await Provider.ListAsync(root, StoragePath.Root, cancellationToken)).Value.Take(10).ToArray();

        // Act
        var stats = new List<Result<StorageEntry>>();
        foreach (var entry in listed)
        {
            stats.Add(await Provider.StatAsync(root, entry.Path, cancellationToken));
        }

        // Assert
        stats.Should().OnlyContain(stat => stat.IsSuccess);
        stats.Select(stat => stat.Value).Should().Equal(listed);
    }

    /// <summary>Verifies that the empty path is the root itself: a directory.</summary>
    [Fact]
    public async Task StatAsync_Root_ReturnsADirectoryWithTheEmptyPath()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();

        // Act
        var result = await Provider.StatAsync(root, StoragePath.Root, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Path.Should().BeEmpty();
        result.Value.Name.Should().BeEmpty();
        result.Value.IsDirectory.Should().BeTrue();
        result.Value.Size.Should().Be(0);
    }

    /// <summary>Verifies that a path at which nothing exists is "not found" for every operation, never "offline".</summary>
    [Fact]
    public async Task AllOperations_MissingPath_ReturnNotFound()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var missing = $"missing-{Guid.NewGuid():N}/file.mkv";

        // Act
        var list = await Provider.ListAsync(root, missing, cancellationToken);
        var stat = await Provider.StatAsync(root, missing, cancellationToken);
        var open = await Provider.OpenReadAsync(root, missing, cancellationToken);

        // Assert
        list.Error.Should().Be(StorageErrors.NotFound);
        stat.Error.Should().Be(StorageErrors.NotFound);
        open.Error.Should().Be(StorageErrors.NotFound);
    }

    /// <summary>Verifies that no operation accepts a path that could leave the root or is not in the common form.</summary>
    /// <param name="path">A path with <c>..</c>, a leading or doubled separator, a backslash, or a control character.</param>
    [Theory]
    [MemberData(nameof(InvalidPaths))]
    public async Task AllOperations_InvalidPath_ReturnPathInvalid(string path)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();

        // Act
        var list = await Provider.ListAsync(root, path, cancellationToken);
        var stat = await Provider.StatAsync(root, path, cancellationToken);
        var open = await Provider.OpenReadAsync(root, path, cancellationToken);

        // Assert
        list.Error.Should().Be(StorageErrors.PathInvalid);
        stat.Error.Should().Be(StorageErrors.PathInvalid);
        open.Error.Should().Be(StorageErrors.PathInvalid);
    }

    /// <summary>Verifies that a root that cannot be reached is offline for every operation, never empty and never "not found".</summary>
    [Fact]
    public async Task AllOperations_UnreachableRoot_ReturnOffline()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetUnreachableRoot();

        // Act
        var list = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);
        var listBelow = await Provider.ListAsync(root, "folder", cancellationToken);
        var stat = await Provider.StatAsync(root, StoragePath.Root, cancellationToken);
        var open = await Provider.OpenReadAsync(root, "folder/file.mkv", cancellationToken);

        // Assert
        list.IsFailure.Should().BeTrue();
        StorageErrors.IsOffline(list.Error).Should().BeTrue();
        StorageErrors.IsOffline(listBelow.Error).Should().BeTrue();
        StorageErrors.IsOffline(stat.Error).Should().BeTrue();
        StorageErrors.IsOffline(open.Error).Should().BeTrue();
    }

    /// <summary>Verifies that a root of another provider's kind is a programming error, not a result.</summary>
    [Fact]
    public async Task ListAsync_RootOfAnotherKind_Throws()
    {
        // Arrange
        var otherKind = Enum.GetValues<StorageKind>().First(kind => kind != Provider.Kind);
        var root = new StorageRoot(otherKind, "anywhere");

        // Act
        var act = () => Provider.ListAsync(root, StoragePath.Root, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that a canceled token stops a listing with the cancellation exception.</summary>
    [Fact]
    public async Task ListAsync_CanceledToken_Throws()
    {
        // Arrange
        var root = fixture.GetRoot();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act
        var act = () => Provider.ListAsync(root, StoragePath.Root, canceled.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>Verifies that listing a file and opening a directory say which of the two the path is.</summary>
    [Fact]
    public async Task ListAndOpen_WrongKindOfEntry_SayWhatThePathIs()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 0, cancellationToken);

        // Act
        var list = await Provider.ListAsync(root, file.Path, cancellationToken);
        var open = await Provider.OpenReadAsync(root, StoragePath.Root, cancellationToken);

        // Assert
        list.Error.Should().Be(StorageErrors.NotADirectory);
        open.Error.Should().Be(StorageErrors.NotAFile);
    }

    /// <summary>Verifies that an opened file is a read-only, seekable stream of the size stat reports.</summary>
    [Fact]
    public async Task OpenReadAsync_File_ReturnsASeekableStreamOfTheStatSize()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 1, cancellationToken);

        // Act
        var result = await Provider.OpenReadAsync(root, file.Path, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await using var stream = result.Value;
        stream.CanRead.Should().BeTrue();
        stream.CanSeek.Should().BeTrue();
        stream.CanWrite.Should().BeFalse();
        stream.Length.Should().Be(file.Size);
        stream.Position.Should().Be(0);
    }

    /// <summary>Verifies that reads after a seek return the bytes a read from the start returns for that range.</summary>
    [Fact]
    public async Task OpenReadAsync_ReadAfterSeek_ReturnsTheBytesOfThatRange()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 4096, cancellationToken);
        var head = new byte[(int)Math.Min(file.Size, 256 * 1024)];
        await using var stream = (await Provider.OpenReadAsync(root, file.Path, cancellationToken)).Value;
        await stream.ReadExactlyAsync(head, cancellationToken);
        var offset = (head.Length / 2) + 1;
        var range = new byte[head.Length - offset];

        // Act
        stream.Seek(offset, SeekOrigin.Begin);
        await stream.ReadExactlyAsync(range, cancellationToken);
        var positionAfterRange = stream.Position;
        stream.Seek(-1, SeekOrigin.Current);
        var lastOfRange = stream.ReadByte();

        // Assert
        range.Should().Equal(head[offset..]);
        positionAfterRange.Should().Be(head.Length);
        lastOfRange.Should().Be(head[^1]);
    }

    /// <summary>Verifies that reading at or after the end returns no bytes instead of failing.</summary>
    [Fact]
    public async Task OpenReadAsync_ReadAtAndPastTheEnd_ReturnsNoBytes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 1, cancellationToken);
        await using var stream = (await Provider.OpenReadAsync(root, file.Path, cancellationToken)).Value;
        var buffer = new byte[16];

        // Act
        stream.Seek(0, SeekOrigin.End);
        var atEnd = await stream.ReadAsync(buffer, cancellationToken);
        stream.Seek(1000, SeekOrigin.End);
        var pastEnd = await stream.ReadAsync(buffer, cancellationToken);
        stream.Seek(-1, SeekOrigin.End);
        var lastByte = await stream.ReadAsync(buffer, cancellationToken);

        // Assert
        atEnd.Should().Be(0);
        pastEnd.Should().Be(0);
        lastByte.Should().Be(1);
    }

    /// <summary>Verifies that two streams on one file keep their own positions, as two players of one film need.</summary>
    [Fact]
    public async Task OpenReadAsync_TwoStreamsOnOneFile_ReadIndependently()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = fixture.GetRoot();
        var file = await FindFileAsync(root, minimumSize: 4096, cancellationToken);
        await using var first = (await Provider.OpenReadAsync(root, file.Path, cancellationToken)).Value;
        await using var second = (await Provider.OpenReadAsync(root, file.Path, cancellationToken)).Value;
        var expected = new byte[4096];
        await first.ReadExactlyAsync(expected, cancellationToken);
        var fromFirst = new byte[1024];
        var fromSecond = new byte[1024];

        // Act: interleaved reads at different positions, the second stream at the same time as the first.
        first.Seek(2048, SeekOrigin.Begin);
        second.Seek(1024, SeekOrigin.Begin);
        await Task.WhenAll(
            first.ReadExactlyAsync(fromFirst, cancellationToken).AsTask(),
            second.ReadExactlyAsync(fromSecond, cancellationToken).AsTask());

        // Assert
        fromFirst.Should().Equal(expected[2048..3072]);
        fromSecond.Should().Equal(expected[1024..2048]);
    }

    /// <summary>Finds a file by listing folders breadth-first from the root. Skips the test when the root has none of that size.</summary>
    /// <param name="root">The root to search.</param>
    /// <param name="minimumSize">The smallest size in bytes the file may have.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The first file found.</returns>
    protected async Task<StorageEntry> FindFileAsync(StorageRoot root, long minimumSize, CancellationToken cancellationToken)
    {
        var directories = new Queue<string>([StoragePath.Root]);
        for (var searched = 0; searched < MaxDirectoriesSearched && directories.TryDequeue(out var directory); searched++)
        {
            var listing = await Provider.ListAsync(root, directory, cancellationToken);
            if (listing.IsFailure)
            {
                continue;
            }

            if (listing.Value.FirstOrDefault(entry => !entry.IsDirectory && entry.Size >= minimumSize) is { } file)
            {
                return file;
            }

            foreach (var entry in listing.Value.Where(entry => entry.IsDirectory))
            {
                directories.Enqueue(entry.Path);
            }
        }

        Assert.Skip($"The root holds no file of at least {minimumSize} bytes in its first {MaxDirectoriesSearched} folders.");
        throw new InvalidOperationException("Unreachable: the line above skips the test.");
    }
}
