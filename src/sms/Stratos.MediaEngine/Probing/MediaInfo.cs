// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;

namespace Stratos.MediaEngine.Probing;

/// <summary>What ffprobe found out about a media file (ENG-03).</summary>
/// <param name="Container">The container names as ffprobe writes them (<c>matroska,webm</c>), or <c>null</c>.</param>
/// <param name="DurationMs">The running time in milliseconds, or <c>null</c> when the file does not say.</param>
/// <param name="Bitrate">The overall bitrate in bits per second, or <c>null</c>.</param>
/// <param name="Streams">Every video, audio, and subtitle stream, in file order. Data and attachment streams are left out.</param>
/// <param name="Chapters">The chapters, in file order.</param>
public sealed record MediaInfo(
    string? Container,
    long? DurationMs,
    long? Bitrate,
    IReadOnlyList<ProbedTrack> Streams,
    IReadOnlyList<MediaChapter> Chapters)
{
    /// <summary>Gets the streams as Core stores them: without the cover pictures, which are images and not video.</summary>
    public IReadOnlyList<MediaStream> StoredStreams => [.. Streams.Where(each => !each.IsAttachedPicture).Select(each => each.Stream)];
}
