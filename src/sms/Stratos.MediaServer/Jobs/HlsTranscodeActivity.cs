// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs;
using Stratos.MediaServer.Streaming.Hls;

namespace Stratos.MediaServer.Jobs;

/// <summary>Counts the open HLS sessions (STR-03a) as the transcodes the job queue waits for: each one runs FFmpeg.</summary>
/// <param name="sessions">The HLS sessions.</param>
internal sealed class HlsTranscodeActivity(HlsSessionManager sessions) : ITranscodeActivity
{
    /// <inheritdoc/>
    public int ActiveTranscodes => sessions.Count;
}
