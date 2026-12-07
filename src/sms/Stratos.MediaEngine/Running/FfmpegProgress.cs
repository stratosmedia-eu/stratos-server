// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>One progress report of FFmpeg (<c>-progress pipe:1</c>), sent about twice a second and once at the end.</summary>
/// <param name="OutTimeMs">How far the output has got, in milliseconds of media time; <c>null</c> before FFmpeg knows it.</param>
/// <param name="Frame">The video frames written so far, or <c>null</c> (audio only, or not reported).</param>
/// <param name="Speed">How fast, relative to real time (<c>2.5</c> means 2.5 times as fast), or <c>null</c> while unknown.</param>
/// <param name="TotalSizeBytes">The bytes written so far, or <c>null</c>.</param>
/// <param name="IsEnd">Whether this is the last report (<c>progress=end</c>).</param>
public sealed record FfmpegProgress(long? OutTimeMs, long? Frame, double? Speed, long? TotalSizeBytes, bool IsEnd);
