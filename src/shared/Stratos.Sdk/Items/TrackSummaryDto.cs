// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// A short description of one audio or subtitle track, enough for a detail page to list languages and pre-select a
/// track before it asks for playback info. The full stream is in <see cref="MediaItemDetailDto.Streams"/>.
/// </summary>
public sealed record TrackSummaryDto
{
    /// <summary>The index of the stream inside the file; the same number playback info and track selection use.</summary>
    public required int Index { get; init; }

    /// <summary>The language as an IETF BCP 47 tag such as <c>en</c>, or as the file names it when no tag is known.</summary>
    public string? Language { get; init; }

    /// <summary>The codec, as its lowercase FFmpeg name: <c>eac3</c> for audio, <c>subrip</c> or <c>ass</c> for subtitles.</summary>
    public required string Codec { get; init; }

    /// <summary>The title stored in the file, for example "Commentary".</summary>
    public string? Title { get; init; }

    /// <summary>Audio: the number of channels.</summary>
    public int? Channels { get; init; }

    /// <summary>Whether the file marks the track as the default of its kind.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Subtitles: whether the track is forced.</summary>
    public bool IsForced { get; init; }

    /// <summary>Subtitles: whether the track comes from a separate file next to the media file.</summary>
    public bool IsExternal { get; init; }
}
