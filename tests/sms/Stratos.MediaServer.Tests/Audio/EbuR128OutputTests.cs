// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Audio;
using Stratos.MediaServer.Audio;

namespace Stratos.MediaServer.Tests.Audio;

/// <summary>Unit tests for <see cref="EbuR128Output"/> parsing edge cases.</summary>
public sealed class EbuR128OutputTests
{
    /// <summary>Verifies that a standard FFmpeg ebur128 summary block is parsed correctly.</summary>
    [Fact]
    public void Parse_StandardSummary_ExtractsAllValues()
    {
        // Arrange
        const string Output = """
            [Parsed_ebur128_0 @ 0x55d1a8e1b300] Summary:

              Integrated loudness:
                I:         -23.4 LUFS
                Threshold: -33.4 LUFS

              Loudness range:
                LRA:         5.8 LU
                Threshold: -43.4 LUFS
                LRA low:   -26.9 LUFS
                LRA high:  -21.1 LUFS

              True peak:
                Peak:       -1.5 dBFS
            """;

        // Act
        var result = EbuR128Output.Parse(Output, 180_000);

        // Assert
        result.Should().NotBeNull();
        result.Should().Be(new LoudnessMeasurement(-23.4, 5.8, -1.5, 180_000));
    }

    /// <summary>Verifies handling of missing lines in the summary block.</summary>
    [Theory]
    [InlineData("missingIntegrated", false)]
    [InlineData("missingRange", true)]
    [InlineData("missingPeak", true)]
    [InlineData("empty", false)]
    [InlineData("noSummaryHeader", false)]
    public void Parse_MissingLines_ReturnsExpectedResult(string scenario, bool expectSuccess)
    {
        // Arrange
        var text = scenario switch
        {
            "missingIntegrated" => """
                [Parsed_ebur128_0 @ 0x55] Summary:
                  Loudness range:
                    LRA:   4.0 LU
                  True peak:
                    Peak: -2.0 dBFS
                """,
            "missingRange" => """
                [Parsed_ebur128_0 @ 0x55] Summary:
                  Integrated loudness:
                    I:    -18.5 LUFS
                  True peak:
                    Peak: -0.5 dBFS
                """,
            "missingPeak" => """
                [Parsed_ebur128_0 @ 0x55] Summary:
                  Integrated loudness:
                    I:    -18.5 LUFS
                  Loudness range:
                    LRA:   3.2 LU
                """,
            "empty" => string.Empty,
            "noSummaryHeader" => "ffmpeg exited with code 1: Invalid data found",
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        // Act
        var result = EbuR128Output.Parse(text, 60_000);

        // Assert
        if (expectSuccess)
        {
            result.Should().NotBeNull();
            result!.IntegratedLufs.Should().Be(-18.5);
            if (scenario == "missingRange")
            {
                result.LoudnessRangeLu.Should().Be(0);
                result.TruePeakDbtp.Should().Be(-0.5);
            }
            else if (scenario == "missingPeak")
            {
                result.LoudnessRangeLu.Should().Be(3.2);
                result.TruePeakDbtp.Should().BeNull();
            }
        }
        else
        {
            result.Should().BeNull();
        }
    }

    /// <summary>Verifies that digital silence (-70.0 LUFS) is parsed correctly.</summary>
    [Fact]
    public void Parse_Silence_ParsesMinusSeventyLufs()
    {
        // Arrange: EBU R128 defines -70.0 LUFS as the absolute silence threshold
        const string Output = """
            [Parsed_ebur128_0 @ 0x55] Summary:

              Integrated loudness:
                I:         -70.0 LUFS
                Threshold: -70.0 LUFS

              Loudness range:
                LRA:         0.0 LU
                Threshold: -70.0 LUFS
                LRA low:   -70.0 LUFS
                LRA high:  -70.0 LUFS

              True peak:
                Peak:       -99.0 dBFS
            """;

        // Act
        var result = EbuR128Output.Parse(Output, 10_000);

        // Assert
        result.Should().NotBeNull();
        result!.IntegratedLufs.Should().Be(-70.0);
        result.LoudnessRangeLu.Should().Be(0.0);
        result.TruePeakDbtp.Should().Be(-99.0);
    }

    /// <summary>Verifies that ebur128 output surrounded by banner lines and per-frame progress logs parses the final summary.</summary>
    [Fact]
    public void Parse_LogWithSurroundingLinesAndPerFrameData_ExtractsFinalSummary()
    {
        // Arrange
        const string FullLog = """
            ffmpeg version 6.1.1 Copyright (c) 2000-2023 the FFmpeg developers
              built with gcc 13 (Ubuntu 13.2.0-23ubuntu4)
              configuration: --prefix=/usr --enable-gpl
            Input #0, flac, from 'test.flac':
              Duration: 00:03:00.00, bitrate: 850 kb/s
              Stream #0:0: Audio: flac, 44100 Hz, stereo, s16
            Stream mapping:
              Stream #0:0 -> #0:0 (flac (native) -> pcm_s16le (native))
            [Parsed_ebur128_0 @ 0x55] t: 0.100000  TARGET:-23 LUFS   M:-30.0 S:-30.0   I: -28.0 LUFS   LRA:   0.0 LU
            [Parsed_ebur128_0 @ 0x55] t: 0.200000  TARGET:-23 LUFS   M:-25.0 S:-26.0   I: -25.5 LUFS   LRA:   1.0 LU
            [Parsed_ebur128_0 @ 0x55] t: 0.300000  TARGET:-23 LUFS   M:-22.0 S:-23.0   I: -24.0 LUFS   LRA:   1.5 LU
            [Parsed_ebur128_0 @ 0x55] Summary:

              Integrated loudness:
                I:         -21.2 LUFS
                Threshold: -31.2 LUFS

              Loudness range:
                LRA:         4.6 LU
                Threshold: -41.2 LUFS
                LRA low:   -24.0 LUFS
                LRA high:  -19.4 LUFS

              True peak:
                Peak:       -0.8 dBFS

            size=N/A time=00:03:00.00 bitrate=N/A speed=125x
            video:0kB audio:31752kB subtitle:0kB other streams:0kB global headers:0kB muxing overhead: unknown
            """;

        // Act
        var result = EbuR128Output.Parse(FullLog, 180_000);

        // Assert
        result.Should().NotBeNull();
        result!.IntegratedLufs.Should().Be(-21.2, "must use summary I value, not preceding per-frame I values");
        result.LoudnessRangeLu.Should().Be(4.6);
        result.TruePeakDbtp.Should().Be(-0.8);
        result.DurationMs.Should().Be(180_000);
    }

    /// <summary>Verifies that decimal parsing is culture-independent regardless of CurrentCulture.</summary>
    [Theory]
    [InlineData("en-US")]
    [InlineData("hr-HR")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Parse_DifferentCultures_ParsesDotDecimalsCorrectly(string cultureName)
    {
        // Arrange
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            const string Output = """
                [Parsed_ebur128_0 @ 0x55] Summary:
                  Integrated loudness:
                    I:         -14.75 LUFS
                  Loudness range:
                    LRA:         7.25 LU
                  True peak:
                    Peak:       -2.50 dBFS
                """;

            // Act
            var result = EbuR128Output.Parse(Output, 50_000);

            // Assert
            result.Should().NotBeNull();
            result!.IntegratedLufs.Should().Be(-14.75);
            result.LoudnessRangeLu.Should().Be(7.25);
            result.TruePeakDbtp.Should().Be(-2.50);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
