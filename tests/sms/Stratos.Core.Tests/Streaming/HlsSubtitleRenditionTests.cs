// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Sessions;

namespace Stratos.Core.Tests.Streaming;

/// <summary>Tests the subtitle renditions of the master playlist and the subtitle media playlist (SUB-03.2).</summary>
public sealed class HlsSubtitleRenditionTests
{
    /// <summary>Verifies that a master playlist without subtitles is unchanged: no media lines and no SUBTITLES attribute.</summary>
    [Fact]
    public void Master_NoSubtitles_HasNoRenditions()
    {
        // Act
        var playlist = HlsPlaylistWriter.Master(5_000_000, audioOnly: false, "main/main.m3u8");

        // Assert
        playlist.Should().Be("#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-INDEPENDENT-SEGMENTS\n#EXT-X-STREAM-INF:BANDWIDTH=5000000\nmain/main.m3u8\n");
    }

    /// <summary>Verifies that each track becomes an EXT-X-MEDIA line of the group the variant names, with quotes removed from the name.</summary>
    [Fact]
    public void Master_TwoSubtitles_WritesRenditionsAndLinksTheVariant()
    {
        // Arrange
        HlsSubtitleRendition[] tracks =
        [
            new("Hrvatski \"SDH\"", "hr", IsDefault: true, IsForced: false, "subtitles/2/main.m3u8?session=a&token=b"),
            new("Subtitles 3", null, IsDefault: false, IsForced: true, "subtitles/3/main.m3u8"),
        ];

        // Act
        var lines = HlsPlaylistWriter.Master(null, audioOnly: false, "main/main.m3u8", tracks).Split('\n');

        // Assert
        lines.Should().Contain("#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"Hrvatski 'SDH'\",LANGUAGE=\"hr\",DEFAULT=YES,AUTOSELECT=YES,FORCED=NO,URI=\"subtitles/2/main.m3u8?session=a&token=b\"");
        lines.Should().Contain("#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"Subtitles 3\",DEFAULT=NO,AUTOSELECT=YES,FORCED=YES,URI=\"subtitles/3/main.m3u8\"");
        lines.Should().Contain(line => line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal) && line.EndsWith(",SUBTITLES=\"subs\"", StringComparison.Ordinal));
    }

    /// <summary>Verifies that the subtitle media playlist is one VOD segment of the item's running time, rounded up.</summary>
    [Fact]
    public void SubtitleMedia_RunningTime_IsOneSegmentOfThatLength()
    {
        // Act
        var playlist = HlsPlaylistWriter.SubtitleMedia(30.2, "../../../subtitles/2.vtt?token=x");

        // Assert
        playlist.Should().Contain("#EXT-X-TARGETDURATION:31\n").And.Contain("#EXTINF:31.000,\n../../../subtitles/2.vtt?token=x\n").And.EndWith("#EXT-X-ENDLIST\n");
    }
}
