// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>The segments a session's media playlist lists.</summary>
/// <param name="Segments">The segments in order, with their length in seconds.</param>
/// <param name="IsComplete">Whether the list is the whole item (VOD, or FFmpeg has reached the end of a file of unknown length).</param>
/// <param name="IsVod">Whether every segment is listed from the start, written or not (the running time is known).</param>
/// <param name="TargetSeconds">The longest segment, rounded up (<c>EXT-X-TARGETDURATION</c>).</param>
public sealed record PlaybackSegmentList(IReadOnlyList<(int Index, double Seconds)> Segments, bool IsComplete, bool IsVod, int TargetSeconds);
