// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Core.Results;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaEngine.Hls;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaServer.Streaming.Hls;

/// <summary>
/// One remux or transcode session (STR-03.1): its working directory in the cache, the FFmpeg run that writes the
/// segments, and which segments are finished. A request for a segment far from what the run writes restarts FFmpeg at
/// that segment (03.5).
/// </summary>
/// <remarks>
/// A segment counts as finished only once FFmpeg's own playlist lists it, so a half-written file is never sent. A new
/// run deletes that playlist first and forgets every segment from its start on, because it writes them again.
/// </remarks>
internal sealed partial class HlsSession : IAsyncDisposable
{
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(200);

    private readonly IFfmpegRunner _runner;
    private readonly MediaInputLease _input;
    private readonly HlsOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<int> _done = [];
    private HlsHardware? _hardware;
    private bool _directFfmpeg;
    private readonly long? _sourceVideoBitrate;
    private readonly int? _sourceVideoHeight;
    private Run? _run;
    private long _lastAccessTicks;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="HlsSession"/> class.</summary>
    /// <param name="id">The session's identifier.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="profileId">The profile that watches.</param>
    /// <param name="signInId">The device's sign-in.</param>
    /// <param name="decision">The plan.</param>
    /// <param name="durationMs">The item's running time, or <c>null</c> when unknown.</param>
    /// <param name="workDirectory">The session's directory; created by the caller, deleted by this session.</param>
    /// <param name="input">The file; the session disposes it.</param>
    /// <param name="toneMapHdr">Whether HDR video must be tone-mapped for this device.</param>
    /// <param name="sourceAudioChannels">The chosen audio stream's channels.</param>
    /// <param name="hardware">The GPU that encodes the video, or <c>null</c> for the CPU; a run that fails on it starts again on the CPU.</param>
    /// <param name="sourceVideoBitrate">The chosen video stream's bitrate, or <c>null</c> when unknown.</param>
    /// <param name="sourceVideoHeight">The chosen video stream's height, or <c>null</c> when unknown.</param>
    /// <param name="runner">Runs FFmpeg.</param>
    /// <param name="options">The session settings.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The log.</param>
    public HlsSession(
        Guid id,
        Guid itemId,
        Guid profileId,
        Guid signInId,
        PlaybackDecision decision,
        long? durationMs,
        string workDirectory,
        MediaInputLease input,
        bool toneMapHdr,
        int? sourceAudioChannels,
        HlsHardware? hardware,
        long? sourceVideoBitrate,
        int? sourceVideoHeight,
        IFfmpegRunner runner,
        HlsOptions options,
        TimeProvider time,
        ILogger logger)
    {
        Id = id;
        ItemId = itemId;
        ProfileId = profileId;
        SignInId = signInId;
        Decision = decision;
        DurationMs = durationMs;
        WorkDirectory = workDirectory;
        ToneMapHdr = toneMapHdr;
        SourceAudioChannels = sourceAudioChannels;
        _hardware = hardware;
        _sourceVideoBitrate = sourceVideoBitrate;
        _sourceVideoHeight = sourceVideoHeight;
        SegmentMs = options.SegmentSeconds * 1000L;
        SegmentCount = durationMs is > 0 ? (int)Math.Ceiling(durationMs.Value / (double)SegmentMs) : null;
        _input = input;
        _runner = runner;
        _options = options;
        _time = time;
        _logger = logger;
        Touch();
    }

    /// <summary>Gets the session's identifier.</summary>
    public Guid Id { get; }

    /// <summary>Gets the item.</summary>
    public Guid ItemId { get; }

    /// <summary>Gets the profile that watches.</summary>
    public Guid ProfileId { get; }

    /// <summary>Gets the device's sign-in.</summary>
    public Guid SignInId { get; }

    /// <summary>Gets the plan.</summary>
    public PlaybackDecision Decision { get; }

    /// <summary>Gets the item's running time, or <c>null</c> when unknown.</summary>
    public long? DurationMs { get; }

    /// <summary>Gets the session's directory.</summary>
    public string WorkDirectory { get; }

    /// <summary>Gets the length of a segment.</summary>
    public long SegmentMs { get; }

    /// <summary>Gets the number of segments, or <c>null</c> when the running time is unknown (FFmpeg's playlist is served then).</summary>
    public int? SegmentCount { get; }

    /// <summary>Gets whether the video is HDR.</summary>
    public bool ToneMapHdr { get; }

    /// <summary>Gets the chosen audio stream's channels.</summary>
    public int? SourceAudioChannels { get; }

    /// <summary>Gets what encodes the video now (<c>copy</c>, <c>libx264</c>, <c>h264_vaapi</c>, …), for the log.</summary>
    public string VideoEncoder => HlsCommandFactory.DescribeVideo(Job(0));

    /// <summary>Gets when the session was last asked for anything.</summary>
    public DateTimeOffset LastAccess => new(Interlocked.Read(ref _lastAccessTicks), TimeSpan.Zero);

    /// <summary>Gets the first segment of the current FFmpeg run, or <c>null</c> when none runs.</summary>
    public int? RunStart => _run?.StartSegment;

    /// <summary>Gets the error of the last FFmpeg run that failed, or <c>null</c>.</summary>
    public Error? Failure { get; private set; }

    /// <summary>Notes a request, which keeps the session from the idle reaper.</summary>
    public void Touch() => Interlocked.Exchange(ref _lastAccessTicks, _time.GetUtcNow().UtcTicks);

    /// <summary>Starts FFmpeg at a segment, stopping the run before it.</summary>
    /// <param name="segment">The first segment to write.</param>
    /// <param name="cancellationToken">Token to cancel the wait for the old run to stop.</param>
    /// <returns>A task that completes when the new run has started.</returns>
    public async Task StartAsync(int segment, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StartLockedAsync(segment).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Waits until a segment is finished, restarting FFmpeg at it when the request is a seek.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="cancellationToken">Token to cancel the wait (the client went away).</param>
    /// <returns>Whether the segment can be sent, and its path.</returns>
    public async Task<(PlaybackSessionFileState State, string? Path)> GetSegmentAsync(int segment, CancellationToken cancellationToken)
    {
        Touch();
        if (segment < 0 || (SegmentCount is { } count && segment >= count))
        {
            return (PlaybackSessionFileState.NotFound, null);
        }

        var deadline = _time.GetUtcNow() + TimeSpan.FromSeconds(_options.SegmentWaitSeconds);
        while (true)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                Refresh();
                if (_done.Contains(segment))
                {
                    return (PlaybackSessionFileState.Ready, Path.Combine(WorkDirectory, HlsCommandFactory.SegmentName(segment)));
                }

                var run = _run;
                if (run is null || run.Task.IsCompleted)
                {
                    if (run is not null && (Failure is not null || run.Task.IsFaulted))
                    {
                        if (_directFfmpeg || run.Task.IsFaulted)
                        {
                            return (PlaybackSessionFileState.Failed, null);
                        }

                        // A run through sme stopped part-way (a damaged cluster): FFmpeg itself continues at the first
                        // segment still missing, once; a second failure ends the stream.
                        var resume = Math.Min(segment, LastDone(run) + 1);
                        LogDirectRetry(_logger, Id, resume, Failure?.Code ?? "unknown");
                        _directFfmpeg = true;
                        await StartLockedAsync(resume).ConfigureAwait(false);
                        goto Wait;
                    }

                    // A run that reached the end of the file wrote every segment from its start: one it did not write is
                    // past the end (the playlist's count is rounded from the running time). Further back is a seek.
                    if (run is not null && segment >= run.StartSegment)
                    {
                        return (PlaybackSessionFileState.NotFound, null);
                    }

                    await StartLockedAsync(segment).ConfigureAwait(false);
                }
                else if (segment < run.StartSegment || segment > LastDone(run) + _options.MaxSegmentsAhead)
                {
                    LogSeek(_logger, Id, segment, run.StartSegment);
                    await StartLockedAsync(segment).ConfigureAwait(false);
                }
            }
            finally
            {
                _gate.Release();
            }

            Wait:
            if (_time.GetUtcNow() >= deadline)
            {
                return (PlaybackSessionFileState.TimedOut, null);
            }

            await Task.Delay(_poll, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Waits until the initialization segment of the current run is there.</summary>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>Whether it can be sent, and its path.</returns>
    public async Task<(PlaybackSessionFileState State, string? Path)> GetInitAsync(CancellationToken cancellationToken)
    {
        Touch();
        var path = Path.Combine(WorkDirectory, HlsCommandFactory.InitName);
        var deadline = _time.GetUtcNow() + TimeSpan.FromSeconds(_options.SegmentWaitSeconds);
        while (true)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                Refresh();

                // FFmpeg writes init.mp4 with the first finished segment of a run.
                if (_done.Count > 0 && File.Exists(path))
                {
                    return (PlaybackSessionFileState.Ready, path);
                }

                if (_run is null)
                {
                    await StartLockedAsync(0).ConfigureAwait(false);
                }
                else if (_run.Task.IsCompleted && (Failure is not null || _run.Task.IsFaulted))
                {
                    return (PlaybackSessionFileState.Failed, null);
                }
            }
            finally
            {
                _gate.Release();
            }

            if (_time.GetUtcNow() >= deadline)
            {
                return (PlaybackSessionFileState.TimedOut, null);
            }

            await Task.Delay(_poll, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Gets the segments FFmpeg has listed so far, for a session of unknown length (its playlist is served as it grows).</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The finished segments in order, and whether FFmpeg has finished the whole file.</returns>
    public async Task<(IReadOnlyList<(int Index, string Duration)> Segments, bool Ended)> ReadFfmpegPlaylistAsync(CancellationToken cancellationToken = default)
    {
        Touch();
        var path = Path.Combine(WorkDirectory, HlsCommandFactory.FfmpegPlaylistName);
        string text;
        try
        {
            text = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : string.Empty;
        }
        catch (IOException)
        {
            // FFmpeg replaces the file as it writes; the next request reads it again.
            text = string.Empty;
        }

        var segments = new List<(int, string)>();
        string? duration = null;
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("#EXTINF:", StringComparison.Ordinal))
            {
                duration = line["#EXTINF:".Length..].TrimEnd(',');
            }
            else if (SegmentLine().Match(line) is { Success: true } match && duration is not null)
            {
                segments.Add((int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), duration));
                duration = null;
            }
        }

        return (segments, text.Contains("#EXT-X-ENDLIST", StringComparison.Ordinal));
    }

    /// <summary>Gets what the media playlist lists: every segment when the running time is known, else what FFmpeg has finished.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The segments.</returns>
    public async Task<PlaybackSegmentList> GetSegmentListAsync(CancellationToken cancellationToken = default)
    {
        var target = (int)((SegmentMs + 999) / 1000);
        if (SegmentCount is { } count)
        {
            Touch();
            var all = Enumerable.Range(0, count)
                .Select(index => (index, Math.Min(SegmentMs, DurationMs!.Value - (index * SegmentMs)) / 1000.0))
                .ToArray();
            return new PlaybackSegmentList(all, IsComplete: true, IsVod: true, target);
        }

        var (segments, ended) = await ReadFfmpegPlaylistAsync(cancellationToken).ConfigureAwait(false);
        var listed = segments
            .Select(each => (each.Index, double.Parse(each.Duration, NumberStyles.Float, CultureInfo.InvariantCulture)))
            .ToArray();
        var longest = listed.Length == 0 ? target : Math.Max(target, (int)Math.Ceiling(listed.Max(each => each.Item2)));
        return new PlaybackSegmentList(listed, ended, IsVod: false, longest);
    }

    /// <summary>Gets what the API layers need to know about the session.</summary>
    /// <returns>The session's owner and plan.</returns>
    public PlaybackSessionInfo ToInfo() => new(Id, ItemId, ProfileId, SignInId, Decision);

    /// <summary>Stops FFmpeg, ends the file's lease, and deletes the directory.</summary>
    /// <returns>A task that completes when the session is gone.</returns>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            await StopRunAsync().ConfigureAwait(false);
            _input.Dispose();
            try
            {
                Directory.Delete(WorkDirectory, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // Already gone.
            }
            catch (IOException exception)
            {
                LogCleanupFailed(_logger, Id, exception.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StartLockedAsync(int segment)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await StopRunAsync().ConfigureAwait(false);

        // The new run writes these again; FFmpeg's playlist starts over with them.
        _done.RemoveWhere(each => each >= segment);
        File.Delete(Path.Combine(WorkDirectory, HlsCommandFactory.FfmpegPlaylistName));
        Failure = null;

        var command = HlsCommandFactory.Build(Job(segment));
        var cancellation = new CancellationTokenSource();
        var options = new FfmpegRunOptions { SlotWait = TimeSpan.FromSeconds(_options.SegmentWaitSeconds), DirectFfmpeg = _directFfmpeg };
        var task = Task.Run(async () =>
        {
            var result = await _runner.RunAsync(command, options, cancellation.Token).ConfigureAwait(false);
            if (result.IsFailure && _hardware is not null)
            {
                // The GPU run failed (a driver, a codec it cannot do): the CPU does it, for this session from now on.
                LogHardwareFailed(_logger, Id, _hardware.Encoder, result.Error.Code);
                _hardware = null;
                File.Delete(Path.Combine(WorkDirectory, HlsCommandFactory.FfmpegPlaylistName));
                result = await _runner.RunAsync(HlsCommandFactory.Build(Job(segment)), options, cancellation.Token).ConfigureAwait(false);
            }

            if (result.IsFailure)
            {
                Failure = result.Error;
                LogRunFailed(_logger, Id, result.Error.Code);
            }

            return result;
        });
        _run = new Run(segment, cancellation, task);
        LogRunStarted(_logger, Id, segment, Decision.Video, Decision.Audio);
    }

    private HlsJob Job(int segment) =>
        new(_input.Input, Decision, WorkDirectory, segment, SegmentMs, ToneMapHdr, SourceAudioChannels, _hardware, _sourceVideoBitrate, _sourceVideoHeight);

    private async Task StopRunAsync()
    {
        if (Interlocked.Exchange(ref _run, null) is not { } run)
        {
            return;
        }

        await run.Cancellation.CancelAsync().ConfigureAwait(false);
        try
        {
            // The runner kills FFmpeg's whole process tree before it throws.
            await run.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The expected end of a stopped run.
        }
        finally
        {
            run.Cancellation.Dispose();
        }
    }

    private void Refresh()
    {
        var path = Path.Combine(WorkDirectory, HlsCommandFactory.FfmpegPlaylistName);
        string text;
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return;
        }

        foreach (Match match in SegmentLine().Matches(text))
        {
            _done.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        }
    }

    private int LastDone(Run run) =>
        _done.Where(each => each >= run.StartSegment).DefaultIfEmpty(run.StartSegment - 1).Max();

    [GeneratedRegex(@"^segment-(\d{1,7})\.m4s$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SegmentLine();

    [LoggerMessage(EventId = 60, Level = LogLevel.Information, Message = "HLS session {SessionId}: FFmpeg starts at segment {Segment} (video {Video}, audio {Audio}).")]
    private static partial void LogRunStarted(ILogger logger, Guid sessionId, int segment, StreamAction video, StreamAction audio);

    [LoggerMessage(EventId = 61, Level = LogLevel.Information, Message = "HLS session {SessionId}: segment {Segment} is far from the run at {RunStart}; FFmpeg starts again there.")]
    private static partial void LogSeek(ILogger logger, Guid sessionId, int segment, int runStart);

    [LoggerMessage(EventId = 62, Level = LogLevel.Warning, Message = "HLS session {SessionId}: FFmpeg failed ({ErrorCode}).")]
    private static partial void LogRunFailed(ILogger logger, Guid sessionId, string errorCode);

    [LoggerMessage(EventId = 69, Level = LogLevel.Warning, Message = "HLS session {SessionId}: the GPU encoder {Encoder} failed ({ErrorCode}); the CPU takes over.")]
    private static partial void LogHardwareFailed(ILogger logger, Guid sessionId, string encoder, string errorCode);

    [LoggerMessage(EventId = 70, Level = LogLevel.Warning, Message = "HLS session {SessionId}: the run failed ({ErrorCode}); FFmpeg without sme continues at segment {Segment}.")]
    private static partial void LogDirectRetry(ILogger logger, Guid sessionId, int segment, string errorCode);

    [LoggerMessage(EventId = 63, Level = LogLevel.Warning, Message = "HLS session {SessionId}: its directory could not be deleted: {Reason}")]
    private static partial void LogCleanupFailed(ILogger logger, Guid sessionId, string reason);

    private sealed record Run(int StartSegment, CancellationTokenSource Cancellation, Task<Result<FfmpegOutput>> Task);
}
