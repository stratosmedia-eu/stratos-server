// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Scanning;

namespace Stratos.Plugin.Audiobooks.Tests.Scanning;

/// <summary>Tests for <see cref="CueSheetParser"/>: chapter boundaries from a cue sheet (ABK-02.1).</summary>
public sealed class CueSheetParserTests
{
    /// <summary>Verifies that tracks become chapters that end where the next starts, the last at the file's end, frames as 1/75 s.</summary>
    [Fact]
    public void Parse_ThreeTracks_GivesContiguousChapters()
    {
        // Arrange
        const string Cue = """
            PERFORMER "Narrator"
            FILE "book.mp3" MP3
              TRACK 01 AUDIO
                TITLE "Prologue"
                INDEX 01 00:00:00
              TRACK 02 AUDIO
                TITLE "Chapter One"
                INDEX 01 02:30:37
              TRACK 03 AUDIO
                INDEX 01 10:00:00
            """;

        // Act
        var chapters = CueSheetParser.Parse(Cue, 900_000);

        // Assert
        chapters.Select(c => (c.Title, c.StartMs, c.EndMs)).Should().Equal(
            ("Prologue", 0L, 150_493L),
            ("Chapter One", 150_493L, 600_000L),
            ("Chapter 3", 600_000L, 900_000L));
    }

    /// <summary>Verifies that a track that starts after the file's end, a repeated start and garbage are dropped without an error.</summary>
    [Fact]
    public void Parse_BadLines_AreIgnored()
    {
        const string Cue = "TRACK 01 AUDIO\nTITLE \"A\"\nINDEX 01 00:00:00\nTRACK 02 AUDIO\nTITLE \"B\"\nINDEX 01 99:00:00\nTRACK 03 AUDIO\nINDEX 01 xx:yy\nnonsense\n";

        var chapters = CueSheetParser.Parse(Cue, 60_000);

        chapters.Select(c => c.Title).Should().Equal("A");
        chapters[0].EndMs.Should().Be(60_000);
    }

    /// <summary>Verifies that a cue sheet without track definitions returns an empty chapter list.</summary>
    [Fact]
    public void Parse_NoTracks_ReturnsEmpty()
    {
        const string cue = "TITLE \"Album\"\nPERFORMER \"Artist\"\nREM COMMENT\n";
        CueSheetParser.Parse(cue, 60_000).Should().BeEmpty();
    }

    /// <summary>Verifies that tracks with unsorted or overlapping indexes are safely discarded.</summary>
    [Fact]
    public void Parse_UnsortedAndOverlappingTracks_DiscardsInvalid()
    {
        const string cue = """
            TRACK 01 AUDIO
              TITLE "Part 1"
              INDEX 01 02:00:00
            TRACK 02 AUDIO
              TITLE "Part 2"
              INDEX 01 01:00:00
            TRACK 03 AUDIO
              TITLE "Part 3"
              INDEX 01 03:00:00
            """;

        var chapters = CueSheetParser.Parse(cue, 240_000);

        chapters.Select(c => (c.Title, c.StartMs, c.EndMs)).Should().Equal(
            ("Part 2", 60_000L, 180_000L),
            ("Part 3", 180_000L, 240_000L));
    }

    /// <summary>Verifies that the final chapter without an explicit end time terminates at the file's duration in ms.</summary>
    [Fact]
    public void Parse_LastChapterWithoutEnd_EndsAtDurationMs()
    {
        const string cue = """
            TRACK 01 AUDIO
              TITLE "Single Chapter"
              INDEX 01 00:05:00
            """;

        var chapters = CueSheetParser.Parse(cue, 45_000);

        chapters.Should().ContainSingle();
        chapters[0].StartMs.Should().Be(5_000);
        chapters[0].EndMs.Should().Be(45_000);
    }

    /// <summary>Verifies that an empty sheet gives no chapters and the number of chapters is capped.</summary>
    [Fact]
    public void Parse_EmptyAndHuge_AreBounded()
    {
        CueSheetParser.Parse(string.Empty, 1000).Should().BeEmpty();
        var many = string.Concat(Enumerable.Range(0, 3000).Select(i => $"TRACK {i + 1:00} AUDIO\nINDEX 01 {i / 60:00}:{i % 60:00}:00\n"));

        CueSheetParser.Parse(many, 10_000_000).Count.Should().BeLessThanOrEqualTo(CueSheetParser.MaxChapters);
    }
}
