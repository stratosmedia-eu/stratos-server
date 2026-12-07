// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Streaming;

/// <summary>The errors of the playback decision and the remux and transcode sessions. Codes start with <c>playback.</c>.</summary>
public static class PlaybackErrors
{
    /// <summary>Gets the error for an item that has no file of its own (a series, a season, a folder).</summary>
    public static Error NotPlayable { get; } = Error.Unprocessable(
        "playback.notPlayable",
        "This item has no file to play. Play one of the items in it.");

    /// <summary>Gets the error for a device that needs a remux or transcode on a server that cannot do one.</summary>
    public static Error TranscodeUnavailable { get; } = Error.Unprocessable(
        "playback.transcodeUnavailable",
        "This device cannot play the file as it is, and the server cannot convert it right now.");

    /// <summary>Gets the error for a built-in device profile that does not exist.</summary>
    /// <param name="name">The name asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error DeviceProfileNotFound(string name) => Error.NotFound(
        "playback.deviceProfileNotFound",
        $"No built-in device profile is called '{name}'.");

    /// <summary>Gets the error for a new remux or transcode while the server runs as many as it allows.</summary>
    public static Error ServerBusy { get; } = Error.RateLimited(
        "playback.serverBusy",
        "The server is converting as many videos as it can. Try again in a moment.");

    /// <summary>Gets the error for a remux or transcode whose FFmpeg run failed.</summary>
    public static Error TranscodeFailed { get; } = Error.Unexpected(
        "playback.transcodeFailed",
        "The server could not convert this video. Try another audio track or quality, or play it on another device.");

    /// <summary>Gets the error for a session that does not exist (stopped, timed out, or of another device).</summary>
    public static Error SessionNotFound { get; } = Error.NotFound(
        "playback.sessionNotFound",
        "This playback has ended. Start it again.");
}
