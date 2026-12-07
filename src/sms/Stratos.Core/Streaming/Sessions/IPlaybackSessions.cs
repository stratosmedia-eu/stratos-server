// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Streaming.Sessions;

/// <summary>
/// Starts the remux and transcode sessions that play an item a device cannot take as it is (STR-02 asks, STR-03
/// implements: HLS in fragmented MP4).
/// </summary>
public interface IPlaybackSessions
{
    /// <summary>Starts a session for a decision that is not direct play.</summary>
    /// <param name="request">The item, the viewer, and the plan.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The session and the path of its playlist, or <see cref="PlaybackErrors.TranscodeUnavailable"/>.</returns>
    Task<Result<PlaybackSessionStart>> StartAsync(PlaybackSessionRequest request, CancellationToken cancellationToken = default);
}
