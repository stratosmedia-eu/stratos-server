// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Tests.Ffmpeg;

/// <summary>Tests the parsers against output recorded from a real FFmpeg 6.1.1.</summary>
public sealed class ToolOutputParserTests
{
    /// <summary>Verifies that the version is read from the first line of the banner.</summary>
    [Fact]
    public void ParseVersion_FfmpegBanner_ReturnsVersionToken()
    {
        // Act
        var version = ToolOutputParser.ParseVersion("ffmpeg", FakeToolRunner.Fixture("ffmpeg-version.txt"));

        // Assert
        version.Should().Be("6.1.1-3ubuntu5");
    }

    /// <summary>Verifies that ffprobe's banner is not accepted as FFmpeg's, so a swapped file is caught.</summary>
    [Fact]
    public void ParseVersion_OtherToolsBanner_ReturnsNull()
    {
        // Act
        var version = ToolOutputParser.ParseVersion("ffmpeg", FakeToolRunner.Fixture("ffprobe-version.txt"));

        // Assert
        version.Should().BeNull();
    }

    /// <summary>
    /// Verifies that text that is no version banner gives no version.
    /// </summary>
    /// <param name="output">The tool output.</param>
    [Theory]
    [InlineData("")]
    [InlineData("hello world")]
    [InlineData("usage: ffmpeg [options]")]
    public void ParseVersion_NotABanner_ReturnsNull(string output)
    {
        // Act
        var version = ToolOutputParser.ParseVersion("ffmpeg", output);

        // Assert
        version.Should().BeNull();
    }

    /// <summary>Verifies that encoder rows below the separator are read and the legend above it is not.</summary>
    [Fact]
    public void ParseCodecNames_EncoderListing_ReturnsRowsAndNoLegend()
    {
        // Act
        var names = ToolOutputParser.ParseCodecNames(FakeToolRunner.Fixture("encoders.txt"));

        // Assert
        names.Should().Contain(["libx264", "libx265", "libsvtav1", "aac", "hevc_vaapi", "mov_text"]);
        names.Should().NotContain(["=", "Video", "Encoders:"]);
        names.Should().HaveCount(16);
    }

    /// <summary>Verifies that decoder rows are read the same way.</summary>
    [Fact]
    public void ParseCodecNames_DecoderListing_ReturnsRows()
    {
        // Act
        var names = ToolOutputParser.ParseCodecNames(FakeToolRunner.Fixture("decoders.txt"));

        // Assert
        names.Should().Contain(["h264", "hevc", "av1", "aac"]);
    }

    /// <summary>Verifies that output without a table gives an empty set instead of an error.</summary>
    [Fact]
    public void ParseCodecNames_NoTable_ReturnsEmpty()
    {
        // Act
        var names = ToolOutputParser.ParseCodecNames("something went wrong");

        // Assert
        names.Should().BeEmpty();
    }

    /// <summary>Verifies that the hardware methods are read in the order FFmpeg lists them.</summary>
    [Fact]
    public void ParseHwAccels_Listing_ReturnsMethodsInOrder()
    {
        // Act
        var methods = ToolOutputParser.ParseHwAccels(FakeToolRunner.Fixture("hwaccels.txt"));

        // Assert
        methods.Should().Equal("vdpau", "cuda", "vaapi", "qsv", "drm", "opencl", "vulkan");
    }

    /// <summary>Verifies that a missing header gives no methods.</summary>
    [Fact]
    public void ParseHwAccels_NoHeader_ReturnsEmpty()
    {
        // Act
        var methods = ToolOutputParser.ParseHwAccels("vaapi\ncuda");

        // Assert
        methods.Should().BeEmpty();
    }
}
