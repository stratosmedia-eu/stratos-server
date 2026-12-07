// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Probing;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Probing;

/// <summary>The bitrate meter (ENG-04): the ffprobe command it builds and the rate it reads from packet sizes.</summary>
public sealed class VideoBitrateMeterTests
{
    private static readonly MediaInput _input = MediaInput.FromFile(Path.Combine(Path.GetTempPath(), "film.mkv"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that a long file is read in six windows spread across it, for the asked stream only, at low priority.
    /// </summary>
    [Fact]
    public async Task MeasureAsync_LongFile_ReadsSixWindowsOfTheAskedStreamAtLowPriority()
    {
        // Arrange
        var runner = new RecordingRunner(Output(Packets(0, 50, 1000)));

        // Act
        var result = await new VideoBitrateMeter(runner).MeasureAsync(_input, 2, 600_000, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var arguments = runner.Command!.Arguments;
        runner.Command.Tool.Should().Be(FfmpegTool.Ffprobe);
        ValueOf(arguments, "-select_streams").Should().Be("2");
        ValueOf(arguments, "-show_entries").Should().Be("packet=pts_time,dts_time,duration_time,size");
        ValueOf(arguments, "-read_intervals").Should().Be("50%+4,150%+4,250%+4,350%+4,450%+4,550%+4");
        runner.Options!.LowPriority.Should().BeTrue();
    }

    /// <summary>Verifies which part of a file is read: all of a short one, and only the start when the length is unknown.</summary>
    /// <param name="durationMs">The running time, or <c>null</c>.</param>
    /// <param name="intervals">The expected <c>-read_intervals</c> value, or <c>null</c> for the whole file.</param>
    [Theory]
    [InlineData(300_000L, null)]
    [InlineData(null, "%+24")]
    [InlineData(0L, "%+24")]
    [InlineData(360_000L, "30%+4,90%+4,150%+4,210%+4,270%+4,330%+4")]
    public async Task MeasureAsync_Duration_ChoosesWhatIsRead(long? durationMs, string? intervals)
    {
        // Arrange
        var runner = new RecordingRunner(Output(Packets(0, 50, 1000)));

        // Act
        await new VideoBitrateMeter(runner).MeasureAsync(_input, 0, durationMs, Cancel);

        // Assert
        var arguments = runner.Command!.Arguments;
        (arguments.Contains("-read_intervals") ? ValueOf(arguments, "-read_intervals") : null).Should().Be(intervals);
    }

    /// <summary>
    /// Verifies the rate: bytes over the time the packets cover, without the gap between two windows, with packets in any
    /// order (B-frames), and a packet read twice counted once.
    /// </summary>
    [Fact]
    public async Task MeasureAsync_TwoWindows_CountsTheCoveredTimeOnly()
    {
        // Arrange: 50 packets of 0.04 s in each window. 1000 bytes each is 200 kbit/s, 3000 bytes is 600 kbit/s; equal
        // times, so 400 kbit/s. The second window comes reversed, and one of its packets twice.
        var second = Packets(100, 50, 3000).Reverse().ToArray();
        var runner = new RecordingRunner(Output([.. Packets(0, 50, 1000), .. second, second[0]]));

        // Act
        var result = await new VideoBitrateMeter(runner).MeasureAsync(_input, 0, 600_000, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(400_000);
    }

    /// <summary>Verifies that packets without a time of presentation use the decoding time, and missing durations still measure.</summary>
    [Fact]
    public async Task MeasureAsync_OnlyDecodingTimesWithoutDurations_StillMeasures()
    {
        // Arrange: 101 packets 0.02 s apart cover 2 s; 101 × 500 bytes in 2 s is 202 kbit/s.
        var packets = Enumerable.Range(0, 101).Select(index => string.Create(CultureInfo.InvariantCulture, $$"""{"dts_time":"{{index * 0.02:0.000000}}","size":"500"}""")).ToArray();
        var runner = new RecordingRunner(Output(packets));

        // Act
        var result = await new VideoBitrateMeter(runner).MeasureAsync(_input, 0, 30_000, Cancel);

        // Assert
        result.Value.Should().Be(202_000);
    }

    /// <summary>Verifies that output which says nothing about the rate is a failed probe.</summary>
    /// <param name="output">ffprobe's standard output.</param>
    [Theory]
    [InlineData("""{"packets":[]}""")]
    [InlineData("""{}""")]
    [InlineData("""[]""")]
    [InlineData("not json")]
    [InlineData("""{"packets":[{"pts_time":"0.000000","duration_time":"0.040000","size":"9000"}]}""")]
    [InlineData("""{"packets":[{"pts_time":"N/A","size":"9000"},{"pts_time":"4.000000"}]}""")]
    public async Task MeasureAsync_TooLittleToTell_Fails(string output)
    {
        // Arrange
        var runner = new RecordingRunner(new FfmpegOutput(output, false, string.Empty));

        // Act
        var result = await new VideoBitrateMeter(runner).MeasureAsync(_input, 0, 600_000, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(FfmpegErrors.FailedCode);
    }

    /// <summary>Verifies that cut-off output is not measured, and that the runner's error comes through.</summary>
    [Fact]
    public async Task MeasureAsync_TruncatedOutputOrRunnerError_Fails()
    {
        // Arrange
        var truncated = new RecordingRunner(Output(Packets(0, 50, 1000)) with { StandardOutputTruncated = true });
        var busy = new RecordingRunner(FfmpegErrors.Busy);

        // Act
        var cut = await new VideoBitrateMeter(truncated).MeasureAsync(_input, 0, 600_000, Cancel);
        var refused = await new VideoBitrateMeter(busy).MeasureAsync(_input, 0, 600_000, Cancel);

        // Assert
        cut.Error.Code.Should().Be(FfmpegErrors.FailedCode);
        refused.Error.Should().Be(FfmpegErrors.Busy);
    }

    private static string[] Packets(double start, int count, int size) =>
        [.. Enumerable.Range(0, count).Select(index => string.Create(
            CultureInfo.InvariantCulture, $$"""{"pts_time":"{{start + (index * 0.04):0.000000}}","duration_time":"0.040000","size":"{{size}}"}"""))];

    private static FfmpegOutput Output(params string[] packets) => new($$"""{"packets":[{{string.Join(',', packets)}}]}""", false, string.Empty);

    private static string ValueOf(IReadOnlyList<string> arguments, string option) => arguments[arguments.ToList().IndexOf(option) + 1];

    private sealed class RecordingRunner(Result<FfmpegOutput> result) : IFfmpegRunner
    {
        public FfmpegCommand? Command { get; private set; }

        public FfmpegRunOptions? Options { get; private set; }

        public Task<Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            (Command, Options) = (command, options);
            return Task.FromResult(result);
        }
    }
}
