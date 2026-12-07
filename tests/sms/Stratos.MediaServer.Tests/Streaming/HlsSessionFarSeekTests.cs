// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Hls;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// Tests the seek rule of <see cref="HlsSession"/> with a fake encoder: a segment far past the last one written (more than
/// <c>MaxSegmentsAhead</c>) restarts the run at that segment, and the answer is that segment. No FFmpeg is needed.
/// </summary>
public sealed class HlsSessionFarSeekTests : IDisposable
{
    private const int SegmentsPerRun = 3;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-hls-farseek-{Guid.NewGuid():N}");

    /// <summary>Removes the work folder of the test.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that asking for a segment more than <c>MaxSegmentsAhead</c> past the last written one restarts the encoder at
    /// that segment, and that the segment is then answered from the new run.
    /// </summary>
    [Fact]
    public async Task GetSegmentAsync_FarPastTheLastWrittenSegment_RestartsTheEncoderAtThatSegment()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        var encoder = new FakeEncoder(_folder);
        var options = new HlsOptions { SegmentSeconds = 6, SegmentWaitSeconds = 5, MaxSegmentsAhead = 4, IdleTimeoutSeconds = 60 };
        await using var session = new HlsSession(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            new PlaybackDecision(PlayMethod.Transcode, [], 0, 1, null, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac", false, 320, 240, null, 2),
            durationMs: 60_000,
            workDirectory: _folder,
            input: new MediaInputLease(MediaInput.FromFile(Path.Combine(_folder, "film.mkv"))),
            toneMapHdr: false,
            sourceAudioChannels: 2,
            hardware: null,
            sourceVideoBitrate: null,
            sourceVideoHeight: null,
            runner: encoder,
            options: options,
            time: TimeProvider.System,
            logger: NullLogger.Instance);
        await session.StartAsync(0, TestContext.Current.CancellationToken);
        var first = await session.GetSegmentAsync(0, TestContext.Current.CancellationToken);

        // Act: the last segment written is 2, so 8 is more than MaxSegmentsAhead (4) past it.
        var far = await session.GetSegmentAsync(8, TestContext.Current.CancellationToken);

        // Assert
        first.State.Should().Be(PlaybackSessionFileState.Ready);
        encoder.Starts.Should().Equal(0, 8);
        session.RunStart.Should().Be(8);
        far.State.Should().Be(PlaybackSessionFileState.Ready);
        far.Path.Should().Be(Path.Combine(_folder, HlsCommandFactory.SegmentName(8)));
    }

    /// <summary>
    /// Verifies that a run that fails after writing segments is started again once, without sme, at the first missing segment,
    /// and that a second failure ends the stream.
    /// </summary>
    [Fact]
    public async Task GetSegmentAsync_RunFailedPartWay_ContinuesWithDirectFfmpegAtTheNextMissingSegment()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        var encoder = new FakeEncoder(_folder) { FailAfterWriting = true, FailDirectToo = false };
        await using var session = NewSession(encoder);
        await session.StartAsync(0, TestContext.Current.CancellationToken);

        // Act: segments 0-2 were written before the failure; 3 is the first missing one.
        var written = await session.GetSegmentAsync(2, TestContext.Current.CancellationToken);
        var next = await session.GetSegmentAsync(3, TestContext.Current.CancellationToken);

        // Assert
        written.State.Should().Be(PlaybackSessionFileState.Ready);
        next.State.Should().Be(PlaybackSessionFileState.Ready);
        encoder.Starts.Should().Equal(0, 3);
        encoder.DirectFlags.Should().Equal(false, true);
    }

    /// <summary>Verifies that when the direct FFmpeg run fails too, the stream ends with a failed answer and no third run starts.</summary>
    [Fact]
    public async Task GetSegmentAsync_DirectRunFailsToo_AnswersFailedWithoutAThirdRun()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        var encoder = new FakeEncoder(_folder) { FailAfterWriting = true, FailDirectToo = true };
        await using var session = NewSession(encoder);
        await session.StartAsync(0, TestContext.Current.CancellationToken);
        await session.GetSegmentAsync(2, TestContext.Current.CancellationToken);

        // Act: 6 is within MaxSegmentsAhead of the last written segment (2), so it waits for the failure instead of seeking.
        var next = await session.GetSegmentAsync(6, TestContext.Current.CancellationToken);
        var later = await session.GetSegmentAsync(7, TestContext.Current.CancellationToken);

        // Assert
        next.State.Should().Be(PlaybackSessionFileState.Failed);
        later.State.Should().Be(PlaybackSessionFileState.Failed);
        encoder.Starts.Should().Equal(0, 3);
    }

    private HlsSession NewSession(FakeEncoder encoder) => new(
        Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
        new PlaybackDecision(PlayMethod.Transcode, [], 0, 1, null, StreamAction.Transcode, StreamAction.Transcode, "h264", "aac", false, 320, 240, null, 2),
        durationMs: 60_000,
        workDirectory: _folder,
        input: new MediaInputLease(MediaInput.FromFile(Path.Combine(_folder, "film.mkv"))),
        toneMapHdr: false,
        sourceAudioChannels: 2,
        hardware: null,
        sourceVideoBitrate: null,
        sourceVideoHeight: null,
        runner: encoder,
        options: new HlsOptions { SegmentSeconds = 6, SegmentWaitSeconds = 5, MaxSegmentsAhead = 4, IdleTimeoutSeconds = 60 },
        time: TimeProvider.System,
        logger: NullLogger.Instance);

    /// <summary>A stand-in encoder: it writes the segments of the run it is started for and waits until it is stopped.</summary>
    private sealed class FakeEncoder(string folder) : IFfmpegRunner
    {
        private readonly List<int> _starts = [];
        private readonly List<bool> _directFlags = [];

        /// <summary>Gets or sets whether a run ends with an error after writing its segments, instead of waiting to be stopped.</summary>
        public bool FailAfterWriting { get; init; }

        /// <summary>Gets or sets whether a run called without sme fails the same way.</summary>
        public bool FailDirectToo { get; init; }

        /// <summary>Whether each run was started without sme, in order.</summary>
        public IReadOnlyList<bool> DirectFlags
        {
            get
            {
                lock (_starts)
                {
                    return _directFlags.ToArray();
                }
            }
        }

        /// <summary>The first segment of every run the encoder was started for, in order.</summary>
        public IReadOnlyList<int> Starts
        {
            get
            {
                lock (_starts)
                {
                    return _starts.ToArray();
                }
            }
        }

        /// <inheritdoc/>
        public async Task<Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            var start = StartNumber(command);
            lock (_starts)
            {
                _starts.Add(start);
                _directFlags.Add(options?.DirectFfmpeg == true);
            }

            var playlist = new StringBuilder("#EXTM3U\n#EXT-X-TARGETDURATION:6\n");
            for (var index = start; index < start + SegmentsPerRun; index += 1)
            {
                await File.WriteAllBytesAsync(Path.Combine(folder, HlsCommandFactory.SegmentName(index)), [0], cancellationToken);
                playlist.Append("#EXTINF:6.0,\n").Append(HlsCommandFactory.SegmentName(index)).Append('\n');
            }

            await File.WriteAllTextAsync(Path.Combine(folder, HlsCommandFactory.FfmpegPlaylistName), playlist.ToString(), cancellationToken);
            if (FailAfterWriting && (options?.DirectFfmpeg != true || FailDirectToo))
            {
                return FfmpegErrors.Failed(1);
            }

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The session stopped this run; a real FFmpeg would be killed here.
            }

            return new FfmpegOutput(string.Empty, false, string.Empty);
        }

        private static int StartNumber(FfmpegCommand command)
        {
            var arguments = command.Arguments.ToArray();
            var index = Array.IndexOf(arguments, "-start_number");
            if (index < 0 || index + 1 >= arguments.Length)
            {
                throw new InvalidOperationException("The HLS command has no -start_number.");
            }

            return int.Parse(arguments[index + 1], CultureInfo.InvariantCulture);
        }
    }
}
