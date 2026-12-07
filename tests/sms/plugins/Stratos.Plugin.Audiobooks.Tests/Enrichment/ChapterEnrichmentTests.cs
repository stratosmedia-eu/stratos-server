// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Probing;
using Stratos.Plugin.Audiobooks.Enrichment;
using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Tests.Enrichment;

/// <summary>Actual generated audio fixtures and timeline normalization for ABK-02.</summary>
public sealed class ChapterEnrichmentTests
{
    /// <summary>Reads chapter boundaries and titles from ID3 CHAP frames in a generated MP3.</summary>
    [Fact]
    public void Read_Id3Fixture_ExtractsChapterBoundariesAndTags()
    {
        using var file = File.OpenRead(Fixture("chapters.mp3"));
        var tags = AudiobookTagReader.Read(file, "chapters.mp3", 2000);

        tags.Chapters.Should().Equal(new BookChapter("Opening", 0, 1000), new BookChapter("Closing", 1000, 2000));
        tags.Title.Should().Be("Tagged Book");
        tags.Authors.Should().Contain("Fixture Author");
        tags.Narrators.Should().Contain("Fixture Narrator");
        file.CanRead.Should().BeTrue("the caller owns the provider stream");
    }

    /// <summary>M4B container chapters from a recorded probe become millisecond spans; tags use the MP4 reader.</summary>
    [Fact]
    public void Read_M4bFixture_ExtractsTitleAndNormalizesProbeChapters()
    {
        var probe = FfprobeParser.Parse(File.ReadAllText(Fixture("chapters.m4b.probe.json")));
        probe.IsSuccess.Should().BeTrue();
        var chapters = AudiobookMetadataStage.Normalize(probe.Value.Chapters, 2000);
        chapters.Should().Equal(new BookChapter("Opening", 0, 1000), new BookChapter("Closing", 1000, 2000));
        using var file = File.OpenRead(Fixture("chapters.m4b"));
        AudiobookTagReader.Read(file, "chapters.m4b", 2000).Album.Should().Be("Tagged Book");
    }

    /// <summary>Verifies that normalizing an empty chapter list returns an empty list.</summary>
    [Fact]
    public void Normalize_NoChapters_ReturnsEmpty()
    {
        var chapters = AudiobookMetadataStage.Normalize([], 60_000);
        chapters.Should().BeEmpty();
    }

    /// <summary>Verifies that unsorted media chapters are ordered by their start time in milliseconds.</summary>
    [Fact]
    public void Normalize_UnsortedChapters_OrdersByStartMs()
    {
        var chapters = AudiobookMetadataStage.Normalize([
            new MediaChapter(2, 40_000, 60_000, "Part Three"),
            new MediaChapter(0, 0, 20_000, "Part One"),
            new MediaChapter(1, 20_000, 40_000, "Part Two"),
        ], 60_000);

        chapters.Select(c => (c.Title, c.StartMs, c.EndMs)).Should().Equal(
            ("Part One", 0L, 20_000L),
            ("Part Two", 20_000L, 40_000L),
            ("Part Three", 40_000L, 60_000L));
    }

    /// <summary>Verifies that overlapping chapters are discarded and contiguous ones kept.</summary>
    [Fact]
    public void Normalize_OverlappingChapters_DiscardsOverlapping()
    {
        var chapters = AudiobookMetadataStage.Normalize([
            new MediaChapter(0, 0, 20_000, "First"),
            new MediaChapter(1, 10_000, 25_000, "Overlapping"),
            new MediaChapter(2, 20_000, 40_000, "Second"),
        ], 40_000);

        chapters.Select(c => (c.Title, c.StartMs, c.EndMs)).Should().Equal(
            ("First", 0L, 20_000L),
            ("Second", 20_000L, 40_000L));
    }

    /// <summary>Verifies that a last chapter with no duration is omitted, and an overlong chapter is clamped to file duration.</summary>
    [Fact]
    public void Normalize_LastChapterWithoutValidEnd_HandledCorrectly()
    {
        var zeroLen = AudiobookMetadataStage.Normalize([
            new MediaChapter(0, 0, 20_000, "First"),
            new MediaChapter(1, 20_000, 20_000, "EmptyLast"),
        ], 30_000);
        zeroLen.Select(c => c.Title).Should().Equal("First");

        var overlong = AudiobookMetadataStage.Normalize([
            new MediaChapter(0, 0, 20_000, "First"),
            new MediaChapter(1, 20_000, 999_999, "LastOverlong"),
        ], 50_000);
        overlong.Select(c => (c.Title, c.StartMs, c.EndMs)).Should().Equal(
            ("First", 0L, 20_000L),
            ("LastOverlong", 20_000L, 50_000L));
    }

    /// <summary>Invalid and overlapping chapters are ignored and the final valid end is clamped to the file.</summary>
    [Fact]
    public void Normalize_MalformedChapters_KeepsAValidTimeline()
    {
        var chapters = AudiobookMetadataStage.Normalize([
            new MediaChapter(0, -1, 100, "negative"),
            new MediaChapter(1, 0, 1000, "first"),
            new MediaChapter(2, 500, 900, "overlap"),
            new MediaChapter(3, 1000, 9000, null),
        ], 2000);

        chapters.Should().Equal(new BookChapter("first", 0, 1000), new BookChapter("Chapter 2", 1000, 2000));
    }

    /// <summary>Disc and chapter numbers compare naturally, without integer overflow from hostile numeric names.</summary>
    [Fact]
    public void FileOrder_DiscAndChapterNumbers_AreNatural()
    {
        string[] files = ["Book/CD 10/1.mp3", "Book/CD 2/10.mp3", "Book/CD 2/2.mp3", "Book/CD 1/1.mp3"];
        files.Order(AudiobookFileOrder.Instance).Should().Equal("Book/CD 1/1.mp3", "Book/CD 2/2.mp3", "Book/CD 2/10.mp3", "Book/CD 10/1.mp3");
        AudiobookFileOrder.Instance.Compare(new string('9', 500), "10").Should().BePositive();
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
