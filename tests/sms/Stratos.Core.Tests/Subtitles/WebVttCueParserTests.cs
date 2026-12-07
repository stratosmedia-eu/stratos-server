// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;

namespace Stratos.Core.Tests.Subtitles;

/// <summary>Tests of <see cref="WebVttCueParser"/>.</summary>
public sealed class WebVttCueParserTests
{
    /// <summary>Verifies a multi-line cue, an hour time, an identifier and cue settings in one track, in order.</summary>
    [Fact]
    public void Parse_MultiLineHoursIdentifierAndSettings_ReturnsCuesInOrder()
    {
        // Arrange
        const string vtt = "WEBVTT\n\nNOTE a comment\n\nintro\n00:00:01.500 --> 00:00:03.000 align:start position:10%\nFirst <i>line</i>\nSecond line\n\n01:02:03.004 --> 01:02:04.000\nLate\n";

        // Act
        var cues = WebVttCueParser.Parse(vtt);

        // Assert
        cues.Should().Equal(
            new SubtitleCue(1500, 3000, "First <i>line</i>\nSecond line"),
            new SubtitleCue(3_723_004, 3_724_000, "Late"));
    }

    /// <summary>Verifies a comma before the milliseconds, a short form without hours, CRLF line ends and short fractions.</summary>
    [Fact]
    public void Parse_CommaShortFormAndCrLf_ReadsTimes()
    {
        // Act
        var cues = WebVttCueParser.Parse("WEBVTT\r\n\r\n00:01,5 --> 00:02,25\r\nA\r\n");

        // Assert
        cues.Should().Equal(new SubtitleCue(1500, 2250, "A"));
    }

    /// <summary>Verifies that a header-only track and a block with an unreadable time give no cues.</summary>
    [Fact]
    public void Parse_EmptyOrBrokenTrack_ReturnsNoCues()
    {
        // Act and assert
        WebVttCueParser.Parse("WEBVTT\n").Should().BeEmpty();
        WebVttCueParser.Parse("WEBVTT\n\nxx --> yy\ntext\n").Should().BeEmpty();
    }
}
