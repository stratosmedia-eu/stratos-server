// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Decisions;

/// <summary>What the server knows about an item's file, for the playback decision (STR-02).</summary>
/// <param name="Container">The container: the file extension, lower case, without the dot (<c>mkv</c>, <c>mp4</c>).</param>
/// <param name="Streams">The streams found by the probe; empty when the file was not probed yet.</param>
/// <param name="SizeBytes">The size of the file, or <c>null</c> when unknown.</param>
/// <param name="DurationMs">The running time, or <c>null</c> when unknown.</param>
public sealed record PlaybackSource(string Container, IReadOnlyList<MediaStreamDto> Streams, long? SizeBytes, long? DurationMs)
{
    /// <summary>
    /// Gets the overall bitrate in bits per second: the file's size over its running time, or, without those, the sum
    /// of the streams' bitrates; <c>null</c> when neither is known.
    /// </summary>
    public long? Bitrate =>
        SizeBytes is > 0 && DurationMs is > 0
            ? SizeBytes.Value * 8 * 1000 / DurationMs.Value
            : Streams.Sum(stream => stream.Bitrate ?? 0) is > 0 and var sum ? sum : null;
}
