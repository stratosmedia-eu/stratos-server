// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>The answer of a session to a request for one of its files.</summary>
public enum PlaybackSessionFileState
{
    /// <summary>The file is complete and can be sent.</summary>
    Ready,

    /// <summary>No such file: past the end of the item, or the session is gone.</summary>
    NotFound,

    /// <summary>FFmpeg did not finish it in time; the client asks again.</summary>
    TimedOut,

    /// <summary>FFmpeg failed for this session.</summary>
    Failed,
}
