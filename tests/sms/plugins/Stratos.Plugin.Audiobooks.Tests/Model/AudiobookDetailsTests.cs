// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Tests.Model;

/// <summary>Tests for <see cref="AudiobookDetails"/>: the checks on a book's timeline.</summary>
public sealed class AudiobookDetailsTests
{
    private static readonly Guid _bookId = Guid.CreateVersion7();
    private static readonly Guid _libraryId = Guid.CreateVersion7();

    /// <summary>Verifies that a single file with chapters inside it is a valid book.</summary>
    [Fact]
    public void Create_SingleFileWithChapters_Succeeds()
    {
        // Act
        var book = AudiobookDetails.Create(_bookId, _libraryId, [new BookFile(null, 60_000)], [new BookChapter("One", 0, 30_000), new BookChapter("Two", 30_000, 60_000)]);

        // Assert
        book.IsSuccess.Should().BeTrue();
        book.Value.DurationMs.Should().Be(60_000);
        book.Value.GetFileStartMs(0).Should().Be(0);
    }

    /// <summary>Verifies that files follow one another on one timeline and a chapter may cross a file boundary.</summary>
    [Fact]
    public void Create_SeveralFiles_StartWhereThePreviousEnds()
    {
        // Act
        var book = AudiobookDetails.Create(
            _bookId,
            _libraryId,
            [new BookFile(Guid.CreateVersion7(), 10_000), new BookFile(null, 20_000), new BookFile(Guid.CreateVersion7(), 5_000)],
            [new BookChapter("Across", 5_000, 15_000)]);

        // Assert
        book.IsSuccess.Should().BeTrue();
        book.Value.GetFileStartMs(1).Should().Be(10_000);
        book.Value.GetFileStartMs(2).Should().Be(30_000);
        book.Value.DurationMs.Should().Be(35_000);
    }

    /// <summary>Verifies the timelines that are refused.</summary>
    /// <param name="scenario">Which mistake the timeline has.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("twoOwnFiles", "audiobooks.duplicateFile")]
    [InlineData("samePartTwice", "audiobooks.duplicateFile")]
    [InlineData("negativeDuration", "audiobooks.negativeDuration")]
    [InlineData("overlap", "audiobooks.invalidChapter")]
    [InlineData("unsorted", "audiobooks.invalidChapter")]
    [InlineData("lastChapterWithoutEnd", "audiobooks.invalidChapter")]
    [InlineData("pastTheEnd", "audiobooks.invalidChapter")]
    [InlineData("blankTitle", "audiobooks.invalidChapter")]
    public void Create_InvalidTimeline_Fails(string scenario, string code)
    {
        // Arrange
        var part = Guid.CreateVersion7();
        (BookFile[] Files, BookChapter[] Chapters) timeline = scenario switch
        {
            "twoOwnFiles" => ([new BookFile(null, 1), new BookFile(null, 1)], []),
            "samePartTwice" => ([new BookFile(part, 1), new BookFile(part, 1)], []),
            "negativeDuration" => ([new BookFile(null, -1)], []),
            "overlap" => ([new BookFile(null, 100)], [new BookChapter("A", 0, 60), new BookChapter("B", 50, 100)]),
            "unsorted" => ([new BookFile(null, 100)], [new BookChapter("A", 40, 80), new BookChapter("B", 10, 30)]),
            "lastChapterWithoutEnd" => ([new BookFile(null, 100)], [new BookChapter("A", 0, 50), new BookChapter("B", 50, 50)]),
            "pastTheEnd" => ([new BookFile(null, 100)], [new BookChapter("A", 0, 101)]),
            _ => ([new BookFile(null, 100)], [new BookChapter(" ", 0, 10)]),
        };

        // Act
        var book = AudiobookDetails.Create(_bookId, _libraryId, timeline.Files, timeline.Chapters);

        // Assert
        book.IsFailure.Should().BeTrue();
        book.Error.Code.Should().Be(code);
    }

    /// <summary>Verifies that an audiobook without chapters is valid, with duration from its files.</summary>
    [Fact]
    public void Create_NoChapters_Succeeds()
    {
        // Act
        var book = AudiobookDetails.Create(_bookId, _libraryId, [new BookFile(null, 120_500)], []);

        // Assert
        book.IsSuccess.Should().BeTrue();
        book.Value.DurationMs.Should().Be(120_500);
        book.Value.Chapters.Should().BeEmpty();
    }

    /// <summary>Verifies that chapter times in milliseconds are preserved and validated.</summary>
    [Fact]
    public void WithTimeline_ChaptersInMilliseconds_PreservesPrecision()
    {
        // Arrange
        var book = AudiobookDetails.Create(_bookId, _libraryId, [], []).Value;
        var chapters = new[]
        {
            new BookChapter("Intro", 0, 15_234),
            new BookChapter("Body", 15_234, 45_678),
            new BookChapter("Outro", 45_678, 60_000),
        };

        // Act
        var updated = book.WithTimeline([new BookFile(null, 60_000)], chapters);

        // Assert
        updated.IsSuccess.Should().BeTrue();
        updated.Value.Chapters.Should().Equal(chapters);
        updated.Value.Chapters[0].StartMs.Should().Be(0);
        updated.Value.Chapters[0].EndMs.Should().Be(15_234);
        updated.Value.Chapters[1].StartMs.Should().Be(15_234);
        updated.Value.Chapters[1].EndMs.Should().Be(45_678);
        updated.Value.Chapters[2].StartMs.Should().Be(45_678);
        updated.Value.Chapters[2].EndMs.Should().Be(60_000);
    }

    /// <summary>Verifies that chapters are kept before the files were read, when the book has no length yet.</summary>
    [Fact]
    public void Create_FilesNotReadYet_KeepsChapters()
    {
        // Act
        var book = AudiobookDetails.Create(_bookId, _libraryId, [new BookFile(null, 0)], [new BookChapter("One", 0, 1_000)]);

        // Assert
        book.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies which published dates are taken.</summary>
    /// <param name="date">The date as given.</param>
    /// <param name="valid">Whether it is taken.</param>
    [Theory]
    [InlineData("1965", true)]
    [InlineData("1965-08", true)]
    [InlineData("1965-08-01", true)]
    [InlineData("1965-13", false)]
    [InlineData("August 1965", false)]
    public void WithPublishedDate_Value_IsCheckedForItsFormat(string date, bool valid)
    {
        // Arrange
        var book = AudiobookDetails.Create(_bookId, _libraryId, [], []).Value;

        // Act
        var dated = book.WithPublishedDate(date);

        // Assert
        dated.IsSuccess.Should().Be(valid);
        if (valid)
        {
            dated.Value.PublishedDate.Should().Be(date);
        }
    }

    /// <summary>Verifies that the same name in another spelling is the same person.</summary>
    [Fact]
    public void FromName_OtherSpelling_HasTheSameIdentityKey()
    {
        // Act
        var first = BookPerson.FromName(Guid.CreateVersion7(), _libraryId, "Frank  Herbert", DateTimeOffset.UnixEpoch, "Herbert, Frank");
        var second = BookPerson.FromName(Guid.CreateVersion7(), _libraryId, " frank herbert ", DateTimeOffset.UnixEpoch);

        // Assert
        first.Name.Should().Be("Frank Herbert");
        first.SortName.Should().Be("Herbert, Frank");
        second.SortName.Should().Be("frank herbert");
        first.IdentityKey.Should().Be(second.IdentityKey).And.Be("name:frank herbert");
    }
}
