// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Music.Queries;

/// <summary>The errors the music API answers with (MUS-07). Something the profile may not see is "not found", never "forbidden" (D-13).</summary>
public static class MusicApiErrors
{
    /// <summary>No artist with that ID that the profile may see.</summary>
    public static Error ArtistNotFound { get; } = Error.NotFound("music.artistNotFound", "There is no such artist.");

    /// <summary>No album with that ID that the profile may see.</summary>
    public static Error AlbumNotFound { get; } = Error.NotFound("music.albumNotFound", "There is no such album.");

    /// <summary>No track with that ID that the profile may see.</summary>
    public static Error TrackNotFound { get; } = Error.NotFound("music.trackNotFound", "There is no such track.");

    /// <summary>The track has no lyrics.</summary>
    public static Error LyricsNotFound { get; } = Error.NotFound("music.lyricsNotFound", "The track has no lyrics.");

    /// <summary>No playlist with that ID of this profile.</summary>
    public static Error PlaylistNotFound { get; } = Error.NotFound("music.playlistNotFound", "There is no such playlist.");

    /// <summary>A track to put in a playlist or the queue does not exist or is not visible.</summary>
    public static Error TracksUnknown { get; } = Error.Unprocessable("music.tracksUnknown", "One of the tracks does not exist.");
}
