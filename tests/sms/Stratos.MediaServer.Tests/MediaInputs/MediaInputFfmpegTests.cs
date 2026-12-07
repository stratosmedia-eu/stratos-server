// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>
/// The NSRC-04 acceptance with the real ffprobe and FFmpeg: a file served by a non-local storage provider is probed, and
/// a seek into its middle decodes the same frame as the local file. Skipped with a message when FFmpeg is missing.
/// </summary>
public sealed class MediaInputFfmpegTests : IAsyncLifetime
{
    private const string FilePath = "Films/Test Clip (2026)/Test Clip (2026).mkv";

    private readonly MediaInputWorld _world = new();
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("stratos-nsrc04-");
    private string _localFile = string.Empty;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        await _world.RequireFfmpegAsync();

        // Six seconds of a moving test pattern under noise (which does not compress), a key frame every second, Matroska with its cues at the end; a few MB, so
        // a seek is a range request and not a skip within what FFmpeg has buffered.
        _localFile = Path.Combine(_directory.FullName, "clip.mkv");
        var make = new FfmpegCommandBuilder()
            .GeneratedInput(FilterGraph.Of(new Filter("testsrc").With("size", "320x240").With("rate", 25).With("duration", 6)))
            .Output(MediaOutput.ToFile(_localFile), output => output.VideoFilter(FilterGraph.Of(new Filter("noise").With("alls", 60).With("allf", "t"))).VideoCodec(new FfmpegCodec("mpeg4")).Option("-g", "25").Option("-q:v", "2").Format("matroska"))
            .Build();
        (await _world.Runner.RunAsync(make, cancellationToken: TestContext.Current.CancellationToken)).IsSuccess.Should().BeTrue();
        _world.Remote.Add(FilePath, await File.ReadAllBytesAsync(_localFile, TestContext.Current.CancellationToken));
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _world.DisposeAsync();
        _directory.Delete(recursive: true);
    }

    /// <summary>Verifies that ffprobe reads a non-local file through the loopback URL: format, duration, and the video stream.</summary>
    [Fact]
    public async Task Probe_RemoteFile_ReadsDurationAndStreams()
    {
        // Arrange
        using var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        lease.Input.Kind.Should().Be(MediaInputKind.LoopbackHttp);

        // Act
        var result = await _world.Runner.RunAsync(new FfprobeCommandBuilder(lease.Input).ShowFormat().ShowStreams().Build(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        using var json = JsonDocument.Parse(result.Value.StandardOutput);
        var format = json.RootElement.GetProperty("format");
        format.GetProperty("format_name").GetString().Should().Contain("matroska");
        double.Parse(format.GetProperty("duration").GetString() ?? string.Empty, CultureInfo.InvariantCulture).Should().BeApproximately(6.0, 0.1);
        var stream = json.RootElement.GetProperty("streams")[0];
        stream.GetProperty("codec_name").GetString().Should().Be("mpeg4");
        stream.GetProperty("width").GetInt32().Should().Be(320);
    }

    /// <summary>
    /// Verifies that seeking works: FFmpeg seeks to 4 s in the non-local file (range requests into the middle of it) and
    /// decodes the same frame as from the local file.
    /// </summary>
    [Fact]
    public async Task SeekAndDecode_RemoteFile_SameFrameAsLocal()
    {
        // Arrange
        using var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        var local = MediaInput.FromFile(_localFile);

        // Act
        var remoteFrame = await DecodeFrameAtAsync(lease.Input, "remote.md5");
        var localFrame = await DecodeFrameAtAsync(local, "local.md5");

        // Assert
        remoteFrame.Should().NotBeEmpty();
        remoteFrame.Should().Be(localFrame);
        var size = new FileInfo(_localFile).Length;
        size.Should().BeGreaterThan(1 << 20);
        _world.Remote.ReadPositions.Should().Contain(
            position => position > size / 4 && position < size,
            "FFmpeg asked for a range in the middle of the file instead of reading it from the start");
    }

    /// <summary>Verifies that FFmpeg fails cleanly once the lease is disposed: the URL no longer works.</summary>
    [Fact]
    public async Task Probe_AfterLeaseDisposed_Fails()
    {
        // Arrange
        var lease = (await _world.Resolver.ResolveAsync(RemoteStorageProvider.Root, FilePath, cancellationToken: TestContext.Current.CancellationToken)).Value;
        lease.Dispose();

        // Act
        var result = await _world.Runner.RunAsync(new FfprobeCommandBuilder(lease.Input).ShowFormat().Build(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("ffmpeg.failed");
    }

    // The checksum line of the first frame decoded after seeking to 4 s, without the timestamp columns.
    private async Task<string> DecodeFrameAtAsync(MediaInput input, string name)
    {
        var output = Path.Combine(_directory.FullName, name);
        var command = new FfmpegCommandBuilder()
            .Input(input, options => options.SeekMs(4_000))
            .Output(MediaOutput.ToFile(output), options => options.VideoFrames(1).Format("framemd5"))
            .Build();
        var result = await _world.Runner.RunAsync(command, cancellationToken: TestContext.Current.CancellationToken);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var line = (await File.ReadAllLinesAsync(output, TestContext.Current.CancellationToken)).Single(text => !text.StartsWith('#'));
        return line.Split(',').Last().Trim();
    }
}
