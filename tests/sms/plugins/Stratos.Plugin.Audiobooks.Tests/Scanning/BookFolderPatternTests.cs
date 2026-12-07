// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Scanning;

namespace Stratos.Plugin.Audiobooks.Tests.Scanning;

/// <summary>Tests for <see cref="BookFolderPattern"/>: author, series and title from the folders (ABK-02.2).</summary>
public sealed class BookFolderPatternTests
{
    /// <summary>Verifies the layouts libraries use.</summary>
    /// <param name="path">The folders, separated by a slash.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="author">The expected author.</param>
    /// <param name="series">The expected series.</param>
    /// <param name="position">The expected place in the series.</param>
    [Theory]
    [InlineData("Dune", "Dune", null, null, null)]
    [InlineData("Frank Herbert - Dune", "Dune", "Frank Herbert", null, null)]
    [InlineData("Frank Herbert/Dune", "Dune", "Frank Herbert", null, null)]
    [InlineData("Frank Herbert/Dune Chronicles/1 - Dune", "Dune", "Frank Herbert", "Dune Chronicles", 1.0)]
    [InlineData("Terry Pratchett/Discworld/Book 2.5 - Interlude", "Interlude", "Terry Pratchett", "Discworld", 2.5)]
    [InlineData("Author/Series/Title Without Number", "Title Without Number", "Author", "Series", null)]
    [InlineData("1984", "1984", null, null, null)]
    public void Guess_CommonLayouts_ReadsTheParts(string path, string title, string? author, string? series, double? position)
    {
        var guess = BookFolderPattern.Guess(path.Split('/'));

        guess.Should().NotBeNull();
        guess!.Title.Should().Be(title);
        guess.Author.Should().Be(author);
        guess.Series.Should().Be(series);
        guess.SeriesPosition.Should().Be(position is null ? null : (decimal)position.Value);
    }

    /// <summary>Verifies that no folder gives no guess.</summary>
    [Fact]
    public void Guess_NoFolders_ReturnsNull() => BookFolderPattern.Guess([]).Should().BeNull();
}
