// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Tests.Commands;

/// <summary>Tests the argument lists the FFmpeg and ffprobe builders produce.</summary>
public sealed class FfmpegCommandBuilderTests
{
    private static readonly string Root = Path.GetFullPath(Path.GetTempPath());

    /// <summary>Verifies that a hostile file name becomes exactly one argument, behind <c>file:</c>, never split or joined.</summary>
    [Fact]
    public void Build_HostileFileName_IsOneLiteralArgument()
    {
        // Arrange
        var path = Path.Combine(Root, "-y a\"; rm -rf ~; echo 'x' $(id) `id`\n-i b.mkv");

        // Act
        var command = new FfmpegCommandBuilder()
            .Input(MediaInput.FromFile(path))
            .Output(MediaOutput.ToFile(Path.Combine(Root, "out.mkv")), output => output.VideoCodec(FfmpegCodec.Copy))
            .Build();

        // Assert
        command.Arguments.Should().ContainSingle(argument => argument.Contains("rm -rf", StringComparison.Ordinal))
            .Which.Should().Be("file:" + path);
        command.Arguments.Should().ContainInConsecutiveOrder("-protocol_whitelist", "file", "-i", "file:" + path);
    }

    /// <summary>Verifies the order FFmpeg needs: global options, input options before their input, then output options before their output.</summary>
    [Fact]
    public void Build_InputsAndOutput_WritesOptionsInFfmpegOrder()
    {
        // Arrange
        var input = Path.Combine(Root, "in.mkv");
        var output = Path.Combine(Root, "out.mp4");

        // Act
        var command = new FfmpegCommandBuilder()
            .Overwrite()
            .Input(MediaInput.FromFile(input), options => options.SeekMs(90_500))
            .Output(MediaOutput.ToFile(output), options => options
                .Map(0, StreamKind.Video, 0)
                .Map(0, StreamKind.Audio, 1, optional: true)
                .VideoCodec(FfmpegCodec.Libx264)
                .AudioCodec(FfmpegCodec.Aac)
                .AudioChannels(2)
                .VideoBitrate(4_000_000)
                .Option("-preset", "veryfast")
                .DurationMs(1_000)
                .Format("mp4"))
            .Build();

        // Assert
        command.Tool.Should().Be(FfmpegTool.Ffmpeg);
        command.Kind.Should().Be(FfmpegJobKind.Transcode);
        command.Arguments.Should().Equal(
            "-hide_banner", "-nostdin", "-v", "error", "-y",
            "-ss", "90.5", "-protocol_whitelist", "file", "-i", "file:" + input,
            "-map", "0:v:0", "-map", "0:a:1?", "-c:v", "libx264", "-c:a", "aac", "-ac", "2", "-b:v", "4000000",
            "-preset", "veryfast", "-t", "1", "-f", "mp4", "file:" + output);
    }

    /// <summary>Verifies that a command never overwrites output files unless asked to.</summary>
    [Fact]
    public void Build_NoOverwrite_UsesNoOverwriteFlag()
    {
        // Act
        var command = new FfmpegCommandBuilder(FfmpegJobKind.Probe)
            .Input(MediaInput.FromFile(Path.Combine(Root, "in.mkv")))
            .Output(MediaOutput.ToFile(Path.Combine(Root, "thumb.jpg")), output => output.VideoFrames(1))
            .Build();

        // Assert
        command.Arguments.Should().Contain("-n").And.NotContain("-y");
        command.Kind.Should().Be(FfmpegJobKind.Probe);
    }

    /// <summary>Verifies that progress goes to the standard output and the null muxer gets its format.</summary>
    [Fact]
    public void Build_WithProgressAndDiscard_AddsProgressPipeAndNullMuxer()
    {
        // Act
        var command = new FfmpegCommandBuilder()
            .WithProgress()
            .Input(MediaInput.FromFile(Path.Combine(Root, "in.mkv")))
            .Output(MediaOutput.Discard)
            .Build();

        // Assert
        command.ReportsProgress.Should().BeTrue();
        command.Arguments.Should().ContainInConsecutiveOrder("-progress", "pipe:1", "-nostats");
        command.Arguments.Should().EndWith(["-f", "null", "-"]);
    }

    /// <summary>Verifies that a loopback input's token is in the arguments but not in the text for logs.</summary>
    [Fact]
    public void ToString_LoopbackInput_HidesToken()
    {
        // Arrange
        var url = new Uri("http://127.0.0.1:8096/internal/media/42?token=s3cret-job-token");

        // Act
        var command = new FfmpegCommandBuilder()
            .Input(MediaInput.FromLoopbackUrl(url))
            .Output(MediaOutput.Discard)
            .Build();

        // Assert
        command.Arguments.Should().ContainInConsecutiveOrder("-protocol_whitelist", "http,tcp", "-i", url.AbsoluteUri);
        command.ToString().Should().NotContain("s3cret-job-token").And.Contain("/internal/media/42?***");
        command.Redact("Error opening http://127.0.0.1:8096/internal/media/42?token=s3cret-job-token").Should().NotContain("s3cret");
    }

    /// <summary>Verifies that a command without an input or an output cannot be built.</summary>
    [Fact]
    public void Build_NoOutput_Throws()
    {
        // Arrange
        var builder = new FfmpegCommandBuilder().Input(MediaInput.FromFile(Path.Combine(Root, "in.mkv")));

        // Act
        var act = builder.Build;

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    /// <summary>Verifies that option names and codec names are checked, so a name can never smuggle in a second option.</summary>
    /// <param name="option">A malformed option name.</param>
    [Theory]
    [InlineData("preset")]
    [InlineData("-preset veryfast")]
    [InlineData("--")]
    [InlineData("-i;")]
    [InlineData("")]
    public void Option_MalformedName_Throws(string option)
    {
        // Act
        var act = () => new FfmpegCommandBuilder().Output(MediaOutput.Discard, output => output.Option(option, "x"));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that codec names are checked and an unset codec value is refused.</summary>
    [Fact]
    public void Codec_MalformedOrDefault_Throws()
    {
        // Act
        var malformed = () => new FfmpegCodec("libx264 -y");
        var unset = () => new FfmpegCommandBuilder().Output(MediaOutput.Discard, output => output.VideoCodec(default));

        // Assert
        malformed.Should().Throw<ArgumentException>();
        unset.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that output paths must be absolute, like inputs.</summary>
    [Fact]
    public void ToFile_RelativePath_Throws()
    {
        // Act
        var act = () => MediaOutput.ToFile("-y.mkv");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies the ffprobe command: JSON, the asked sections once each, a whitelist, and the input last.</summary>
    [Fact]
    public void FfprobeBuild_AllSections_WritesJsonProbe()
    {
        // Arrange
        var path = Path.Combine(Root, "-show_format \"; rm -rf ~.mkv");

        // Act
        var command = new FfprobeCommandBuilder(MediaInput.FromFile(path))
            .ShowFormat()
            .ShowStreams()
            .ShowChapters()
            .ShowStreams()
            .Option("-analyzeduration", "10000000")
            .Build();

        // Assert
        command.Tool.Should().Be(FfmpegTool.Ffprobe);
        command.Kind.Should().Be(FfmpegJobKind.Probe);
        command.Arguments.Should().Equal(
            "-hide_banner", "-v", "error", "-print_format", "json",
            "-show_format", "-show_streams", "-show_chapters",
            "-analyzeduration", "10000000",
            "-protocol_whitelist", "file", "-i", "file:" + path);
    }

    /// <summary>Verifies that an ffprobe command without a section cannot be built.</summary>
    [Fact]
    public void FfprobeBuild_NoSection_Throws()
    {
        // Act
        var act = new FfprobeCommandBuilder(MediaInput.FromFile(Path.Combine(Root, "a.mkv"))).Build;

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }
}
