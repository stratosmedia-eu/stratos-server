// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Lyrics;

/// <summary>The lyrics of a track (MUS-05): synced lines when known, and always the plain words when there are any.</summary>
/// <param name="TrackId">The track.</param>
/// <param name="Source">Where they came from.</param>
/// <param name="Lines">The synced lines in time order; empty when only plain text is known.</param>
/// <param name="Plain">The words without times; <c>null</c> when there are none.</param>
/// <param name="IsInstrumental">Whether the track has no words (LRCLIB's answer).</param>
/// <param name="CheckedAt">When they were found, or when nothing was found.</param>
public sealed record TrackLyrics(Guid TrackId, LyricsSource Source, IReadOnlyList<LyricsLine> Lines, string? Plain, bool IsInstrumental, DateTimeOffset CheckedAt)
{
    /// <summary>Gets a value indicating whether the lyrics have a time on every line.</summary>
    public bool IsSynced => Lines.Count > 0;

    /// <summary>Makes lyrics from text that may be LRC.</summary>
    /// <param name="trackId">The track.</param>
    /// <param name="source">Where the text came from.</param>
    /// <param name="text">The text: LRC, or plain words.</param>
    /// <param name="checkedAt">When it was found.</param>
    /// <returns>The lyrics, or <c>null</c> when the text holds no words.</returns>
    public static TrackLyrics? FromText(Guid trackId, LyricsSource source, string? text, DateTimeOffset checkedAt)
    {
        var parsed = LrcParser.Parse(text);
        return parsed.Plain is null ? null : new(trackId, source, parsed.Lines, parsed.Plain, false, checkedAt);
    }

    /// <summary>Makes the record of lyrics nobody had.</summary>
    /// <param name="trackId">The track.</param>
    /// <param name="checkedAt">When it was looked for.</param>
    /// <returns>The record.</returns>
    public static TrackLyrics NotFound(Guid trackId, DateTimeOffset checkedAt) => new(trackId, LyricsSource.None, [], null, false, checkedAt);
}
