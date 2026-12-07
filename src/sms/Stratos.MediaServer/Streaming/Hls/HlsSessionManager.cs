// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Transcoding;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Streaming.Hls;

/// <summary>
/// The HLS remux and transcode sessions of the server (STR-03): starts them for the playback decision, finds them for
/// the playlist and segment requests, stops them on request or when idle, and deletes their files.
/// </summary>
/// <remarks>
/// Sessions live in memory and their files in <c>{CacheDir}/transcodes/{session}</c>; a restart of the server ends every
/// session, and <see cref="HlsSessionReaper"/> deletes what a previous run left behind. One device (sign-in) has one
/// session at a time: a new one stops the one before (another audio track, another item).
/// </remarks>
internal sealed partial class HlsSessionManager : IPlaybackSessions, IPlaybackSessionFiles, IAsyncDisposable
{
    /// <summary>The directory below the cache directory that holds the sessions.</summary>
    public const string DirectoryName = "transcodes";

    /// <summary>The media type of an HLS playlist.</summary>
    public const string PlaylistContentType = "application/vnd.apple.mpegurl";

    private readonly ConcurrentDictionary<Guid, HlsSession> _sessions = new();
    private readonly IMediaItemRepository _items;
    private readonly ILibraryRepository _libraries;
    private readonly ILibraryPathGuard _pathGuard;
    private readonly IStorageRootResolver _rootResolver;
    private readonly IMediaInputResolver _inputs;
    private readonly IFfmpegRunner _runner;
    private readonly IFfmpegProvider _ffmpeg;
    private readonly TranscodingCapabilityProbe _transcoding;
    private readonly HlsOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<HlsSessionManager> _logger;
    private readonly SemaphoreSlim _startGate = new(1, 1);

    /// <summary>Initializes a new instance of the <see cref="HlsSessionManager"/> class.</summary>
    /// <param name="items">The items and their streams.</param>
    /// <param name="libraries">The libraries and their roots.</param>
    /// <param name="pathGuard">The path guard for files of this server.</param>
    /// <param name="inputs">Hands FFmpeg the file (a path, or a loopback URL for a share).</param>
    /// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
    /// <param name="runner">Runs FFmpeg.</param>
    /// <param name="ffmpeg">Tells whether FFmpeg is there.</param>
    /// <param name="stratos">The server's directories.</param>
    /// <param name="transcoding">The probe's matrix of working GPU encoders.</param>
    /// <param name="options">The session settings.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The log.</param>
    public HlsSessionManager(
        IMediaItemRepository items,
        ILibraryRepository libraries,
        ILibraryPathGuard pathGuard,
        IStorageRootResolver rootResolver,
        IMediaInputResolver inputs,
        IFfmpegRunner runner,
        IFfmpegProvider ffmpeg,
        TranscodingCapabilityProbe transcoding,
        IOptions<StratosOptions> stratos,
        IOptions<HlsOptions> options,
        TimeProvider time,
        ILogger<HlsSessionManager> logger)
    {
        _items = items;
        _libraries = libraries;
        _pathGuard = pathGuard;
        _rootResolver = rootResolver;
        _inputs = inputs;
        _runner = runner;
        _ffmpeg = ffmpeg;
        _transcoding = transcoding;
        _options = options.Value;
        _time = time;
        _logger = logger;
        RootDirectory = Path.Combine(stratos.Value.CacheDir, DirectoryName);
    }

    /// <summary>Gets the directory that holds the sessions' directories.</summary>
    public string RootDirectory { get; }

    /// <summary>Gets the number of sessions.</summary>
    public int Count => _sessions.Count;

    /// <summary>Gets the URL path of a session's master playlist (without the stream token).</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="sessionId">The session.</param>
    /// <returns>The path.</returns>
    public static string MasterPath(Guid itemId, Guid sessionId) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/v1/items/{itemId}/stream/master.m3u8?session={sessionId:N}");

    /// <inheritdoc/>
    public async Task<Result<PlaybackSessionStart>> StartAsync(PlaybackSessionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Decision.Method == PlayMethod.DirectPlay)
        {
            throw new ArgumentException("Direct play needs no session.", nameof(request));
        }

        if ((await _ffmpeg.GetAsync(cancellationToken).ConfigureAwait(false)).Toolchain is null)
        {
            return PlaybackErrors.TranscodeUnavailable;
        }

        if (await _items.GetByIdAsync(request.ItemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path } item)
        {
            return MediaItemErrors.NotFound(request.ItemId);
        }

        var root = (await _libraries.GetByIdAsync(item.LibraryId, cancellationToken).ConfigureAwait(false))?.Roots.FirstOrDefault(each => each.Id == rootId);
        if (root is null)
        {
            return MediaItemErrors.NotFound(request.ItemId);
        }

        var streams = await _items.GetStreamsAsync(request.ItemId, cancellationToken).ConfigureAwait(false);
        var subtitle = request.Decision.SubtitleStreamIndex is { } subtitleIndex ? streams.FirstOrDefault(each => each.Index == subtitleIndex) : null;
        if (request.Decision.BurnInSubtitles && subtitle is not null && !IsImageSubtitle(subtitle.Codec))
        {
            // Drawing text subtitles needs libass and a file path; not in this baseline (image subtitles are overlaid).
            LogTextBurnInRefused(_logger, request.ItemId, subtitle.Codec);
            return PlaybackErrors.TranscodeUnavailable;
        }

        // The root is read the way the scan reads it (with its stored logon); the path guard checks a local file like direct play does.
        var storageRoot = await _rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false);
        if (root.Kind == StorageKind.Local)
        {
            var fullPath = LocalStorageProvider.GetFullPath(storageRoot, path);
            if (fullPath.IsFailure || !await _pathGuard.IsInsideLibraryAsync(fullPath.Value, cancellationToken).ConfigureAwait(false))
            {
                return MediaItemErrors.NotFound(request.ItemId);
            }
        }

        var lifetime = TimeSpan.FromMilliseconds(Math.Clamp((request.DurationMs ?? 0) + 3_600_000, 3_600_000, IMediaInputResolver.MaxLifetime.TotalMilliseconds));
        var lease = await _inputs.ResolveAsync(storageRoot, path, lifetime, cancellationToken).ConfigureAwait(false);
        if (lease.IsFailure)
        {
            return StorageErrors.IsOffline(lease.Error) ? lease.Error : MediaItemErrors.NotFound(request.ItemId);
        }

        var video = request.Decision.VideoStreamIndex is { } videoIndex ? streams.FirstOrDefault(each => each.Index == videoIndex) : null;
        var audio = request.Decision.AudioStreamIndex is { } audioIndex ? streams.FirstOrDefault(each => each.Index == audioIndex) : null;
        var id = Guid.CreateVersion7();
        var directory = Path.Combine(RootDirectory, id.ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        var hardware = request.Decision.Video == StreamAction.Transcode && !string.Equals(request.Decision.VideoCodec, "hevc", StringComparison.OrdinalIgnoreCase)
            ? HlsHardwareSelector.Select(_transcoding.Get(), HlsHardwareSelector.FindRenderNode(), video?.Codec, video?.BitDepth)
            : null;
        var session = new HlsSession(
            id,
            request.ItemId,
            request.ProfileId,
            request.SignInId,
            request.Decision,
            request.DurationMs,
            directory,
            lease.Value,
            request.Decision.ToneMapHdr,
            audio?.Channels,
            hardware,
            video?.Bitrate,
            video?.Height,
            _runner,
            _options,
            _time,
            _logger);

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // One session per device: the one it had before stops.
            foreach (var old in _sessions.Values.Where(each => each.SignInId == request.SignInId).ToArray())
            {
                await StopAsync(old.Id, CancellationToken.None).ConfigureAwait(false);
            }

            if (_sessions.Count >= _options.MaxSessions)
            {
                await session.DisposeAsync().ConfigureAwait(false);
                return PlaybackErrors.ServerBusy;
            }

            _sessions[id] = session;
        }
        finally
        {
            _startGate.Release();
        }

        var start = request.StartPositionMs is > 0 ? (int)(request.StartPositionMs.Value / session.SegmentMs) : 0;
        await session.StartAsync(session.SegmentCount is { } count ? Math.Min(start, count - 1) : start, cancellationToken).ConfigureAwait(false);
        LogStarted(_logger, id, request.ItemId, request.Decision.Method);
        LogEncoder(_logger, id, request.ItemId, session.VideoEncoder);
        return new PlaybackSessionStart(id, MasterPath(request.ItemId, id), PlaylistContentType);
    }

    /// <summary>Finds a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>The session, or <c>null</c>.</returns>
    public HlsSession? Find(Guid sessionId) => _sessions.TryGetValue(sessionId, out var session) ? session : null;

    /// <inheritdoc/>
    PlaybackSessionInfo? IPlaybackSessionFiles.Find(Guid sessionId) => Find(sessionId)?.ToInfo();

    /// <summary>Gets the open sessions themselves (the resources read model, SSM-10.2).</summary>
    public IReadOnlyList<HlsSession> Active => [.. _sessions.Values];

    /// <summary>Lists every open session (the status read model, ADM-04).</summary>
    /// <returns>The open sessions.</returns>
    public IReadOnlyList<PlaybackSessionInfo> ListAll() => [.. _sessions.Values.Select(each => each.ToInfo())];

    /// <inheritdoc/>
    public IReadOnlyList<PlaybackSessionInfo> ListForSignIn(Guid signInId) =>
        [.. _sessions.Values.Where(each => each.SignInId == signInId).Select(each => each.ToInfo())];

    /// <inheritdoc/>
    public async Task<PlaybackSegmentList?> GetSegmentsAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        Find(sessionId) is { } session ? await session.GetSegmentListAsync(cancellationToken).ConfigureAwait(false) : null;

    /// <inheritdoc/>
    public async Task<PlaybackSessionFile> GetInitAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (Find(sessionId) is not { } session)
        {
            return new PlaybackSessionFile(PlaybackSessionFileState.NotFound, null);
        }

        try
        {
            var (state, path) = await session.GetInitAsync(cancellationToken).ConfigureAwait(false);
            return new PlaybackSessionFile(state, path);
        }
        catch (ObjectDisposedException)
        {
            // Stopped while the request waited.
            return new PlaybackSessionFile(PlaybackSessionFileState.NotFound, null);
        }
    }

    /// <inheritdoc/>
    public async Task<PlaybackSessionFile> GetSegmentAsync(Guid sessionId, int segment, CancellationToken cancellationToken = default)
    {
        if (Find(sessionId) is not { } session)
        {
            return new PlaybackSessionFile(PlaybackSessionFileState.NotFound, null);
        }

        try
        {
            var (state, path) = await session.GetSegmentAsync(segment, cancellationToken).ConfigureAwait(false);
            return new PlaybackSessionFile(state, path);
        }
        catch (ObjectDisposedException)
        {
            return new PlaybackSessionFile(PlaybackSessionFileState.NotFound, null);
        }
    }

    /// <summary>Stops a session and deletes its files.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Token that, when already cancelled, keeps the stop from starting. A stop that has started always finishes: the process must not be left running (D-40).</param>
    /// <returns><c>true</c> when it existed.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled before the stop starts.</exception>
    public async Task<bool> StopAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_sessions.TryRemove(sessionId, out var session))
        {
            return false;
        }

        await session.DisposeAsync().ConfigureAwait(false);
        LogStopped(_logger, sessionId);
        return true;
    }

    /// <summary>Stops every session that had no request for longer than the idle timeout (STR-03.6).</summary>
    /// <param name="cancellationToken">The host's stop token: no new session is stopped after it is cancelled; the one being stopped finishes (D-40).</param>
    /// <returns>The number of sessions stopped.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled between two sessions.</exception>
    public async Task<int> ReapIdleAsync(CancellationToken cancellationToken = default)
    {
        var limit = _time.GetUtcNow() - TimeSpan.FromSeconds(_options.IdleTimeoutSeconds);
        var stopped = 0;
        foreach (var session in _sessions.Values.Where(each => each.LastAccess < limit).ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await StopAsync(session.Id, CancellationToken.None).ConfigureAwait(false))
            {
                stopped++;
            }
        }

        return stopped;
    }

    /// <summary>Deletes session directories no session in memory owns: what a previous run of the server left.</summary>
    public void DeleteOrphans()
    {
        if (!Directory.Exists(RootDirectory))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(RootDirectory))
        {
            if (Guid.TryParseExact(Path.GetFileName(directory), "N", out var id) && _sessions.ContainsKey(id))
            {
                continue;
            }

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException exception)
            {
                LogOrphanFailed(_logger, directory, exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                LogOrphanFailed(_logger, directory, exception.Message);
            }
        }
    }

    /// <summary>Stops every session (the server stops).</summary>
    /// <returns>A task that completes when they are gone.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (var id in _sessions.Keys.ToArray())
        {
            await StopAsync(id).ConfigureAwait(false);
        }

        _startGate.Dispose();
    }

    private static bool IsImageSubtitle(string codec) =>
        codec is "hdmv_pgs_subtitle" or "dvd_subtitle" or "dvb_subtitle" or "xsub";

    [LoggerMessage(EventId = 64, Level = LogLevel.Information, Message = "HLS session {SessionId} started for item {ItemId} ({Method}).")]
    private static partial void LogStarted(ILogger logger, Guid sessionId, Guid itemId, PlayMethod method);

    [LoggerMessage(EventId = 68, Level = LogLevel.Information, Message = "HLS session {SessionId} (item {ItemId}): video encoder {Encoder}.")]
    private static partial void LogEncoder(ILogger logger, Guid sessionId, Guid itemId, string encoder);

    [LoggerMessage(EventId = 65, Level = LogLevel.Information, Message = "HLS session {SessionId} stopped; its files are deleted.")]
    private static partial void LogStopped(ILogger logger, Guid sessionId);

    [LoggerMessage(EventId = 66, Level = LogLevel.Warning, Message = "Item {ItemId}: the {Codec} subtitle would have to be drawn into the video, which the server cannot do yet.")]
    private static partial void LogTextBurnInRefused(ILogger logger, Guid itemId, string codec);

    [LoggerMessage(EventId = 67, Level = LogLevel.Warning, Message = "A transcode directory left from an earlier run could not be deleted ({Directory}): {Reason}")]
    private static partial void LogOrphanFailed(ILogger logger, string directory, string reason);
}
