// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>What a successful FFmpeg or ffprobe run wrote.</summary>
/// <param name="StandardOutput">The standard output as text (ffprobe's JSON), empty when it carried progress.</param>
/// <param name="StandardOutputTruncated">Whether the standard output was longer than the runner keeps (16 Mi characters).</param>
/// <param name="StandardErrorTail">The end of the error output (warnings), with job tokens removed.</param>
public sealed record FfmpegOutput(string StandardOutput, bool StandardOutputTruncated, string StandardErrorTail);
