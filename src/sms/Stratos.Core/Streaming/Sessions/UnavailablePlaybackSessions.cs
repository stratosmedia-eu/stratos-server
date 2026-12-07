// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Streaming.Sessions;

/// <summary>
/// The <see cref="IPlaybackSessions"/> of a server that cannot remux or transcode (no FFmpeg, or a host that registers
/// none): every start is <see cref="PlaybackErrors.TranscodeUnavailable"/>. The host replaces it with the HLS sessions.
/// </summary>
public sealed class UnavailablePlaybackSessions : IPlaybackSessions
{
    /// <inheritdoc/>
    public Task<Result<PlaybackSessionStart>> StartAsync(PlaybackSessionRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<PlaybackSessionStart>>(PlaybackErrors.TranscodeUnavailable);
}
