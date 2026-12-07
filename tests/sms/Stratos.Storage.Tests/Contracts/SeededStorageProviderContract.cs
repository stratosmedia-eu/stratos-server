// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Storage.Tests.Contracts;

/// <summary>
/// The contract suite for a provider whose fixture wrote <see cref="SeededTree"/> into the root: on top of
/// <see cref="StorageProviderContract"/> it checks names, sizes, and content exactly.
/// </summary>
/// <param name="fixture">The provider under test and its seeded root.</param>
public abstract class SeededStorageProviderContract(StorageContractFixture fixture) : StorageProviderContract(fixture)
{
    private readonly StorageContractFixture _fixture = fixture;

    /// <summary>Gets ranges of the seeded film: the start, across a buffer boundary, the last bytes, more than is left.</summary>
    public static TheoryData<long, int> FilmRanges => new()
    {
        { 0, 1 },
        { 0, 4096 },
        { 65_530, 12 },
        { 131_071, 70_000 },
        { 299_990, 10 },
        { 299_990, 500 },
    };

    /// <summary>Verifies that the root lists exactly the seeded entries, hidden ones included, folders marked as folders.</summary>
    [Fact]
    public async Task ListAsync_SeededRoot_ReturnsEveryEntry()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();

        // Act
        var result = await Provider.ListAsync(root, StoragePath.Root, cancellationToken);

        // Assert
        result.Value.Select(entry => (entry.Path, entry.IsDirectory, entry.Size)).Should().Equal(
            (".hidden", true, 0L),
            ("movies", true, 0L),
            ("music", true, 0L),
            (SeededTree.EmptyFile, false, 0L));
    }

    /// <summary>Verifies that names with Unicode letters, spaces, and an ampersand come back as they were written.</summary>
    [Fact]
    public async Task ListAsync_FolderWithUnicodeNames_ReturnsNamesUnchanged()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();

        // Act
        var folders = await Provider.ListAsync(root, "movies", cancellationToken);
        var files = await Provider.ListAsync(root, "movies/Größe & Šuma", cancellationToken);

        // Assert
        folders.Value.Select(entry => entry.Name).Should().Equal("Alpha (2001)", "Größe & Šuma", "empty");
        files.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Path = SeededTree.UnicodeFile, Name = "Čaj für zwei.mp4", IsDirectory = false, Size = (long)SeededTree.Files[SeededTree.UnicodeFile] });
    }

    /// <summary>Verifies that an empty folder is an empty list: reachable and empty is not offline.</summary>
    [Fact]
    public async Task ListAsync_EmptyDirectory_ReturnsAnEmptyList()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();

        // Act
        var result = await Provider.ListAsync(root, SeededTree.EmptyDirectory, cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    /// <summary>Verifies that stat reports the exact size of each seeded file.</summary>
    [Fact]
    public async Task StatAsync_SeededFiles_ReturnTheirSizes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();

        // Act
        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var path in SeededTree.Files.Keys)
        {
            var stat = await Provider.StatAsync(root, path, cancellationToken);
            sizes[path] = stat.Value.IsDirectory ? -1 : stat.Value.Size;
        }

        // Assert
        sizes.Should().Equal(SeededTree.Files.ToDictionary(file => file.Key, file => (long)file.Value));
    }

    /// <summary>Verifies that every seeded file reads back byte for byte, the empty one included.</summary>
    [Fact]
    public async Task OpenReadAsync_SeededFiles_ReturnTheirContent()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();

        foreach (var path in SeededTree.Files.Keys)
        {
            // Act
            await using var stream = (await Provider.OpenReadAsync(root, path, cancellationToken)).Value;
            using var content = new MemoryStream();
            await stream.CopyToAsync(content, cancellationToken);

            // Assert
            content.ToArray().Should().Equal(SeededTree.GetContent(path), "'{0}' was seeded with this content", path);
        }
    }

    /// <summary>Verifies that a range read returns exactly the seeded bytes of that range, and stops at the end of the file.</summary>
    /// <param name="offset">Where the range starts.</param>
    /// <param name="count">How many bytes are asked for; the last range asks for more than the file has left.</param>
    [Theory]
    [MemberData(nameof(FilmRanges))]
    public async Task OpenReadAsync_RangeOfSeededFilm_ReturnsExactlyThoseBytes(long offset, int count)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();
        var expected = SeededTree.GetContent(SeededTree.Film).AsSpan((int)offset).ToArray();
        expected = expected[..Math.Min(count, expected.Length)];
        await using var stream = (await Provider.OpenReadAsync(root, SeededTree.Film, cancellationToken)).Value;
        var buffer = new byte[count];

        // Act
        stream.Position = offset;
        var read = await stream.ReadAtLeastAsync(buffer, count, throwOnEndOfStream: false, cancellationToken);

        // Assert
        buffer[..read].Should().Equal(expected);
        stream.Position.Should().Be(offset + expected.Length);
    }

    /// <summary>Verifies that several streams read different ranges of one file at the same time without mixing them up.</summary>
    [Fact]
    public async Task OpenReadAsync_ParallelRangeReads_EachReturnsItsOwnRange()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = _fixture.GetRoot();
        var content = SeededTree.GetContent(SeededTree.Film);
        var offsets = Enumerable.Range(0, 6).Select(index => index * 45_000).ToArray();

        // Act
        var ranges = await Task.WhenAll(offsets.Select(async offset =>
        {
            await using var stream = (await Provider.OpenReadAsync(root, SeededTree.Film, cancellationToken)).Value;
            var buffer = new byte[40_000];
            stream.Seek(offset, SeekOrigin.Begin);
            await stream.ReadExactlyAsync(buffer, cancellationToken);
            return buffer;
        }));

        // Assert
        for (var index = 0; index < offsets.Length; index++)
        {
            ranges[index].Should().Equal(content[offsets[index]..(offsets[index] + 40_000)]);
        }
    }
}
