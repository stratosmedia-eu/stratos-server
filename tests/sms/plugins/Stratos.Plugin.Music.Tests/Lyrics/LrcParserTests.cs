// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Lyrics;

namespace Stratos.Plugin.Music.Tests.Lyrics;

/// <summary>Tests for <see cref="LrcParser"/>: synced and plain lyrics (MUS-05).</summary>
public sealed class LrcParserTests
{
    /// <summary>Verifies an LRC file with tags, an offset, a line with two times, word times, and fractions of every length.</summary>
    [Fact]
    public void Parse_LrcWithTagsOffsetAndRepeats_GivesOrderedLines()
    {
        // Arrange
        const string Text = "[ar:ABBA]\r\n[ti:Dancing Queen]\r\n[offset:+500]\r\n[00:10.5]You can dance\r\n[00:12.34][01:00.000]<00:12.34>Having <00:13.00>the time\r\n[00:20]\r\n";

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert
        lines.Should().Equal(
            new LyricsLine(10_000, "You can dance"),
            new LyricsLine(11_840, "Having the time"),
            new LyricsLine(19_500, string.Empty),
            new LyricsLine(59_500, "Having the time"));
        plain.Should().Be("You can dance\nHaving the time\nHaving the time");
    }

    /// <summary>Verifies that text without times is plain lyrics, with its blank edges trimmed and its blank lines between verses kept.</summary>
    [Fact]
    public void Parse_PlainText_KeepsVerses()
    {
        // Act
        var (lines, plain) = LrcParser.Parse("\n\nFirst verse\n  line two  \n\nSecond verse\n\n");

        // Assert
        lines.Should().BeEmpty();
        plain.Should().Be("First verse\nline two\n\nSecond verse");
    }

    /// <summary>Verifies that nothing, blanks, and tags alone are no lyrics.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("   \n ")]
    [InlineData("[ar:Someone]\n[ti:Something]")]
    [InlineData("[00:01.00]\n[00:02.00]")]
    public void Parse_NoWords_IsNothing(string? text)
    {
        // Act
        var (lines, plain) = LrcParser.Parse(text);

        // Assert
        lines.Should().BeEmpty();
        plain.Should().BeNull();
    }

    /// <summary>Verifies that the stored form reads back as the same lines, minutes past an hour included.</summary>
    [Fact]
    public void Format_ThenParse_RoundTrips()
    {
        // Arrange
        LyricsLine[] lines = [new(0, "Start"), new(61_230, "Minute"), new(3_725_990, "Long track")];

        // Act
        var text = LrcParser.Format(lines);
        var (parsed, _) = LrcParser.Parse(text);

        // Assert
        text.Should().Be("[00:00.00]Start\n[01:01.23]Minute\n[62:05.99]Long track");
        parsed.Should().Equal(lines);
    }

    /// <summary>Verifies that very long lyrics are cut at a line within the limit.</summary>
    [Fact]
    public void Parse_TooLong_IsCutAtALine()
    {
        // Arrange
        var text = string.Join('\n', Enumerable.Repeat(new string('a', 99), 2000));

        // Act
        var (_, plain) = LrcParser.Parse(text);

        // Assert
        plain!.Length.Should().BeLessThanOrEqualTo(LrcParser.MaxLength);
        plain.Should().EndWith(new string('a', 99));
    }

    /// <summary>Verifies that several timestamps on a single line produce multiple ordered lines with the same text.</summary>
    [Fact]
    public void Parse_MultipleTimestampsOnOneLine_GivesMultipleOrderedLines()
    {
        // Arrange
        const string Text = "[00:10.00][00:30.00][00:20.00]Chorus line\n";

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert
        lines.Should().Equal(
            new LyricsLine(10_000, "Chorus line"),
            new LyricsLine(20_000, "Chorus line"),
            new LyricsLine(30_000, "Chorus line"));
        plain.Should().Be("Chorus line\nChorus line\nChorus line");
    }

    /// <summary>Verifies that negative and positive offset tags shift timestamps appropriately and clamp to zero.</summary>
    [Theory]
    [InlineData("[offset:+1000]\n[00:00.500]Intro\n[00:02.000]Verse", 0, 1000)]
    [InlineData("[offset:-1000]\n[00:01.000]Intro", 2000, 2000)]
    [InlineData("[OFFSET: 500 ]\n[00:01.000]Intro", 500, 500)]
    public void Parse_OffsetTag_ShiftsTimeAndClampsAtZero(string text, long expectedFirstMs, long expectedLastMs)
    {
        // Act
        var (lines, _) = LrcParser.Parse(text);

        // Assert
        lines[0].TimeMs.Should().Be(expectedFirstMs);
        lines[^1].TimeMs.Should().Be(expectedLastMs);
    }

    /// <summary>Verifies 0, 1, 2, and 3-digit fractions, as well as colon separators.</summary>
    [Theory]
    [InlineData("[01:02]No fraction", 62_000)]
    [InlineData("[01:02.3]One digit", 62_300)]
    [InlineData("[01:02.34]Two digits", 62_340)]
    [InlineData("[01:02.345]Three digits", 62_345)]
    [InlineData("[01:02:34]Colon fraction", 62_340)]
    public void Parse_FractionFormats_ParsesMillisecondPrecision(string text, long expectedMs)
    {
        // Act
        var (lines, _) = LrcParser.Parse(text);

        // Assert
        lines.Should().ContainSingle().Which.TimeMs.Should().Be(expectedMs);
    }

    /// <summary>Verifies that enhanced LRC word timestamps are stripped and text spacing is cleaned.</summary>
    [Fact]
    public void Parse_WordTimestamps_AreIgnoredAndCleaned()
    {
        // Arrange
        const string Text = "[00:05.00]<00:05.00>Never <00:05.50>gonna <00:06.00>give <00:06.50>you <00:07.00>up";

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert
        lines.Should().Equal(new LyricsLine(5000, "Never gonna give you up"));
        plain.Should().Be("Never gonna give you up");
    }

    /// <summary>Verifies that blank lines and non-time metadata tags are ignored in synced lyrics.</summary>
    [Fact]
    public void Parse_BlankAndMetadataLinesInSynced_AreIgnored()
    {
        // Arrange
        const string Text = """
            [ar:Queen]
            [al:A Night at the Opera]
            [ti:Bohemian Rhapsody]
            [by:Someone]
            [#comment]

            [00:01.00]Is this the real life?

            [00:05.00]Is this just fantasy?
            """;

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert
        lines.Should().Equal(
            new LyricsLine(1000, "Is this the real life?"),
            new LyricsLine(5000, "Is this just fantasy?"));
        plain.Should().Be("Is this the real life?\nIs this just fantasy?");
    }

    /// <summary>Verifies that metadata tags in plain text lyrics are ignored while preserving verse structure.</summary>
    [Fact]
    public void Parse_MetadataInPlainText_IsIgnored()
    {
        // Arrange
        const string Text = """
            [ar:Artist]
            [ti:Song]

            Verse 1 line 1
            Verse 1 line 2

            Verse 2 line 1
            """;

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert
        lines.Should().BeEmpty();
        plain.Should().Be("Verse 1 line 1\nVerse 1 line 2\n\nVerse 2 line 1");
    }

    /// <summary>
    /// Documents current behavior with a leading Byte Order Mark (BOM, U+FEFF):
    /// string.Trim() in .NET does not treat U+FEFF as whitespace, so ^\[ fails to match the first line.
    /// The first line is treated as untimed text and dropped from synced lines.
    /// </summary>
    [Fact]
    public void Parse_WithLeadingBom_FirstLineDroppedDueToNoBomStripping()
    {
        // Arrange
        const string Text = "\uFEFF[00:01.00]Line with BOM\n[00:02.00]Second line";

        // Act
        var (lines, plain) = LrcParser.Parse(Text);

        // Assert - documents bug/limitation: first line fails to parse as timed line
        lines.Should().Equal(new LyricsLine(2000, "Second line"));
        plain.Should().Be("Second line");
    }
}
