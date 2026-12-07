// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Tags;

/// <summary>
/// What an audio file's tags say, the same for every tag format (ID3v2, Vorbis comments, MP4, APE, ASF). Every text is
/// cleaned (<see cref="Model.MusicText.Clean"/>); a field the file does not have is <c>null</c> or empty.
/// </summary>
public sealed record AudioTags
{
    /// <summary>Gets tags of a file that has none, or could not be read.</summary>
    public static AudioTags Empty { get; } = new();

    /// <summary>Gets the track title.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the album title.</summary>
    public string? Album { get; init; }

    /// <summary>Gets the album artist credit as one text (<c>ALBUMARTIST</c>).</summary>
    public string? AlbumArtist { get; init; }

    /// <summary>Gets the album artists one by one (several <c>ALBUMARTIST</c> values, or <c>ALBUMARTISTS</c>).</summary>
    public IReadOnlyList<string> AlbumArtists { get; init; } = [];

    /// <summary>Gets the sort names of <see cref="AlbumArtists"/>, by position.</summary>
    public IReadOnlyList<string> AlbumArtistsSort { get; init; } = [];

    /// <summary>Gets the MusicBrainz IDs of <see cref="AlbumArtists"/>, by position.</summary>
    public IReadOnlyList<Guid> AlbumArtistIds { get; init; } = [];

    /// <summary>Gets the track artist credit as one text (<c>ARTIST</c>: "Daft Punk feat. Pharrell Williams").</summary>
    public string? Artist { get; init; }

    /// <summary>Gets the track artists one by one (several <c>ARTIST</c> values, or <c>ARTISTS</c>).</summary>
    public IReadOnlyList<string> Artists { get; init; } = [];

    /// <summary>Gets the sort names of <see cref="Artists"/>, by position.</summary>
    public IReadOnlyList<string> ArtistsSort { get; init; } = [];

    /// <summary>Gets the MusicBrainz IDs of <see cref="Artists"/>, by position.</summary>
    public IReadOnlyList<Guid> ArtistIds { get; init; } = [];

    /// <summary>Gets the composers.</summary>
    public IReadOnlyList<string> Composers { get; init; } = [];

    /// <summary>Gets the conductors.</summary>
    public IReadOnlyList<string> Conductors { get; init; } = [];

    /// <summary>Gets the lyricists.</summary>
    public IReadOnlyList<string> Lyricists { get; init; } = [];

    /// <summary>Gets the arrangers.</summary>
    public IReadOnlyList<string> Arrangers { get; init; } = [];

    /// <summary>Gets the remixers.</summary>
    public IReadOnlyList<string> Remixers { get; init; } = [];

    /// <summary>Gets the genres.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Gets the track number, 1 or more.</summary>
    public int? TrackNumber { get; init; }

    /// <summary>Gets the disc number, 1 or more.</summary>
    public int? DiscNumber { get; init; }

    /// <summary>Gets the disc's own name (<c>DISCSUBTITLE</c>).</summary>
    public string? DiscSubtitle { get; init; }

    /// <summary>Gets the release date as precise as tagged (<c>YYYY</c>, <c>YYYY-MM</c>, <c>YYYY-MM-DD</c>).</summary>
    public string? ReleaseDate { get; init; }

    /// <summary>Gets the year of the first release (<c>ORIGINALDATE</c>, <c>ORIGINALYEAR</c>).</summary>
    public int? OriginalYear { get; init; }

    /// <summary>Gets a value indicating whether the album is a compilation of various artists.</summary>
    public bool IsCompilation { get; init; }

    /// <summary>Gets the MusicBrainz release type as tagged, in lower case (<c>album</c>, <c>single</c>, …).</summary>
    public string? ReleaseType { get; init; }

    /// <summary>Gets the MusicBrainz release ID.</summary>
    public Guid? ReleaseId { get; init; }

    /// <summary>Gets the MusicBrainz release group ID.</summary>
    public Guid? ReleaseGroupId { get; init; }

    /// <summary>Gets the MusicBrainz recording ID (Picard's "MusicBrainz Track Id").</summary>
    public Guid? RecordingId { get; init; }

    /// <summary>Gets the MusicBrainz release track ID.</summary>
    public Guid? ReleaseTrackId { get; init; }

    /// <summary>Gets the recording's ISRC, compact and upper case.</summary>
    public string? Isrc { get; init; }

    /// <summary>Gets the classical work.</summary>
    public string? Work { get; init; }

    /// <summary>Gets the movement's name.</summary>
    public string? MovementName { get; init; }

    /// <summary>Gets the movement's number.</summary>
    public int? MovementNumber { get; init; }

    /// <summary>Gets how many movements the work has.</summary>
    public int? MovementCount { get; init; }

    /// <summary>Gets the lyrics stored in the file, as one text (plain, or LRC lines); MUS-05 reads them.</summary>
    public string? Lyrics { get; init; }

    /// <summary>Gets a value indicating whether the file holds a picture (a cover).</summary>
    public bool HasPicture { get; init; }
}
