// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>
/// The files of the running remux and transcode sessions (STR-03), for every API that serves them: the native HLS routes
/// and the Jellyfin-compatible ones (JFC-04b). Each caller checks that the session is the caller's before it serves it.
/// </summary>
public interface IPlaybackSessionFiles
{
    /// <summary>Finds a session.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>The session, or <c>null</c> when it does not exist (stopped, idle, never started).</returns>
    PlaybackSessionInfo? Find(Guid sessionId);

    /// <summary>Lists the sessions a sign-in started (at most one today).</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <returns>The sessions.</returns>
    IReadOnlyList<PlaybackSessionInfo> ListForSignIn(Guid signInId);

    /// <summary>Gets the segments the media playlist lists.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The list, or <c>null</c> when the session does not exist.</returns>
    Task<PlaybackSegmentList?> GetSegmentsAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Waits for the initialization segment.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The file, or <see cref="PlaybackSessionFileState.NotFound"/> when the session does not exist.</returns>
    Task<PlaybackSessionFile> GetInitAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Waits for a segment, restarting FFmpeg at it when the request is a seek.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="segment">The segment.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The file, or <see cref="PlaybackSessionFileState.NotFound"/> when there is no such segment or session.</returns>
    Task<PlaybackSessionFile> GetSegmentAsync(Guid sessionId, int segment, CancellationToken cancellationToken = default);

    /// <summary>Stops a session and deletes its files.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Token that, when already cancelled, keeps the stop from starting; a stop that has started always finishes (D-40).</param>
    /// <returns><c>true</c> when it existed.</returns>
    Task<bool> StopAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
