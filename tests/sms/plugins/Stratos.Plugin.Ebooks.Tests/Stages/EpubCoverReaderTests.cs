// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Plugin.Ebooks.Stages;
using Stratos.Plugin.Ebooks.Tests.Reading;

namespace Stratos.Plugin.Ebooks.Tests.Stages;

/// <summary>Tests for <see cref="EpubCoverReader"/>: embedded cover extraction and format detection.</summary>
public sealed class EpubCoverReaderTests
{
    private readonly EpubCoverReader _reader = new();

    /// <summary>Verifies that CanRead only accepts EPUB files.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="expected">Whether it can be read.</param>
    [Theory]
    [InlineData("book.epub", true)]
    [InlineData("BOOK.EPUB", true)]
    [InlineData("folder/book.epub", true)]
    [InlineData("book.pdf", false)]
    [InlineData("book.cbz", false)]
    [InlineData("book.txt", false)]
    public void CanRead_Extensions_MatchesEpubOnly(string path, bool expected)
    {
        // Act
        var result = _reader.CanRead(path);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>Verifies that ReadAsync returns cover image bytes for a valid EPUB.</summary>
    [Fact]
    public async Task ReadAsync_ValidEpubWithCover_ReturnsCoverBytes()
    {
        // Arrange
        var file = TestBooks.Epub(TestBooks.Epub3Package, extra: new Dictionary<string, byte[]> { ["OEBPS/images/cover.png"] = TestBooks.Png });
        using var stream = new MemoryStream(file);

        // Act
        var result = await _reader.ReadAsync(stream, "book.epub", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(TestBooks.Png);
    }

    /// <summary>Verifies that ReadAsync returns NotFound when the book has no cover.</summary>
    [Fact]
    public async Task ReadAsync_EpubWithoutCover_ReturnsNotFound()
    {
        // Arrange
        var file = TestBooks.Epub(TestBooks.Epub3Package);
        using var stream = new MemoryStream(file);

        // Act
        var result = await _reader.ReadAsync(stream, "book.epub", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ImageErrors.NotFound);
    }

    /// <summary>Verifies that ReadAsync returns NotFound when the OPF is missing.</summary>
    [Fact]
    public async Task ReadAsync_MissingOpf_ReturnsNotFound()
    {
        // Arrange
        using var stream = new MemoryStream([1, 2, 3, 4]);

        // Act
        var result = await _reader.ReadAsync(stream, "book.epub", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ImageErrors.NotFound);
    }

    /// <summary>Verifies that ReadAsync throws ArgumentNullException when stream is null.</summary>
    [Fact]
    public async Task ReadAsync_NullStream_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _reader.ReadAsync(null!, "book.epub", TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    /// <summary>Verifies that ReadAsync throws OperationCanceledException when token is cancelled.</summary>
    [Fact]
    public async Task ReadAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using var stream = new MemoryStream(TestBooks.Png);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var act = () => _reader.ReadAsync(stream, "book.epub", cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
