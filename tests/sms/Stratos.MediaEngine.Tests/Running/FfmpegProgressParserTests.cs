// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the parser of <c>-progress pipe:1</c> with blocks as FFmpeg 6.1 writes them.</summary>
public sealed class FfmpegProgressParserTests
{
    /// <summary>Verifies that each block becomes one report, that <c>N/A</c> is null, and that the last block is marked.</summary>
    [Fact]
    public void Feed_TwoBlocks_ReportsEach()
    {
        // Arrange
        var reports = new List<FfmpegProgress>();
        var parser = new FfmpegProgressParser(reports.Add);
        string[] lines =
        [
            "frame=0", "fps=0.00", "stream_0_0_q=-0.0", "bitrate=N/A", "total_size=N/A", "out_time_us=N/A",
            "out_time_ms=N/A", "out_time=N/A", "dup_frames=0", "drop_frames=0", "speed=N/A", "progress=continue",
            "frame=125", "fps=62.37", "bitrate=1450.2kbits/s", "total_size=905216", "out_time_us=5005000",
            "out_time_ms=5005000", "out_time=00:00:05.005000", "speed=2.49x", "progress=end",
        ];

        // Act
        foreach (var line in lines)
        {
            parser.Feed(line);
        }

        // Assert
        reports.Should().Equal(
            new FfmpegProgress(null, 0, null, null, false),
            new FfmpegProgress(5005, 125, 2.49, 905216, true));
    }

    /// <summary>Verifies that lines that are not <c>key=value</c> and unknown keys are ignored.</summary>
    [Fact]
    public void Feed_UnknownLines_AreIgnored()
    {
        // Arrange
        var reports = new List<FfmpegProgress>();
        var parser = new FfmpegProgressParser(reports.Add);

        // Act
        parser.Feed(string.Empty);
        parser.Feed("garbage");
        parser.Feed("=value");
        parser.Feed("new_key_from_ffmpeg_8=1");
        parser.Feed("out_time_us=-1");
        parser.Feed("progress=continue");

        // Assert
        reports.Should().ContainSingle().Which.Should().Be(new FfmpegProgress(null, null, null, null, false));
    }
}
