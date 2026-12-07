// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Sdk.Music;

/// <summary>An artist of a music library (GLOSSARY: artist). One per library: a profile that sees two music libraries sees an artist of both twice.</summary>
/// <param name="Id">The artist's ID.</param>
/// <param name="LibraryId">The library the artist belongs to.</param>
/// <param name="Name">The name as shown.</param>
/// <param name="SortName">The name to sort by ("Beatles, The").</param>
/// <param name="AlbumCount">How many albums credit the artist as album artist.</param>
public sealed record ArtistDto(Guid Id, Guid LibraryId, string Name, string SortName, int AlbumCount)
{
    /// <summary>Gets the MusicBrainz artist ID, when known.</summary>
    public Guid? MusicBrainzArtistId { get; init; }
}

/// <summary>An artist with the albums they made and the albums they appear on.</summary>
/// <param name="Artist">The artist.</param>
/// <param name="Albums">The albums that credit the artist as album artist, newest first.</param>
/// <param name="AppearsOn">Other albums with a track the artist is credited on (featured, composer, conductor…), newest first.</param>
public sealed record ArtistDetailDto(ArtistDto Artist, IReadOnlyList<AlbumDto> Albums, IReadOnlyList<AlbumDto> AppearsOn);

/// <summary>An artist named on an album or a track.</summary>
/// <param name="Id">The artist's ID.</param>
/// <param name="Name">The name.</param>
public sealed record ArtistRefDto(Guid Id, string Name);

/// <summary>One artist of a track in one role.</summary>
/// <param name="Id">The artist's ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Role">What the artist did on the track.</param>
public sealed record TrackArtistDto(Guid Id, string Name, ArtistRole Role);

/// <summary>An album (an item of kind <c>album</c>; GLOSSARY: album).</summary>
/// <param name="Id">The album's item ID.</param>
/// <param name="LibraryId">The library.</param>
/// <param name="Title">The title.</param>
/// <param name="AlbumArtist">The album artist credit as shown ("Simon &amp; Garfunkel", "Various Artists").</param>
/// <param name="Artists">The album artists one by one; empty for a compilation.</param>
/// <param name="IsCompilation">Whether the album is a compilation of various artists.</param>
/// <param name="TrackCount">How many tracks the library has of it.</param>
/// <param name="DateAdded">When the album was first found.</param>
public sealed record AlbumDto(
    Guid Id,
    Guid LibraryId,
    string Title,
    string AlbumArtist,
    IReadOnlyList<ArtistRefDto> Artists,
    bool IsCompilation,
    int TrackCount,
    DateTimeOffset DateAdded)
{
    /// <summary>Gets the release year.</summary>
    public int? Year { get; init; }

    /// <summary>Gets the release date as precise as known (<c>YYYY</c>, <c>YYYY-MM</c>, <c>YYYY-MM-DD</c>).</summary>
    public string? ReleaseDate { get; init; }

    /// <summary>Gets the year this music was first released.</summary>
    public int? OriginalYear { get; init; }

    /// <summary>Gets the MusicBrainz primary type (<c>album</c>, <c>single</c>, <c>ep</c>, <c>broadcast</c>, <c>other</c>).</summary>
    public string? PrimaryType { get; init; }

    /// <summary>Gets the total duration of its tracks in the library, in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the genres in tag order.</summary>
    public IReadOnlyList<string> Genres { get; init => field = value ?? []; } = [];

    /// <summary>Gets the album's external IDs (<c>musicbrainz.release</c>, <c>musicbrainz.releasegroup</c>).</summary>
    public ExternalIdsDto ExternalIds { get; init => field = value ?? ExternalIdsDto.Empty; } = ExternalIdsDto.Empty;

    /// <summary>Gets the album's images (its cover is <see cref="ImageType.Primary"/>).</summary>
    public IReadOnlyList<ImageInfoDto> Images { get; init => field = value ?? []; } = [];
}

/// <summary>A disc of an album that has a name of its own.</summary>
/// <param name="Number">The disc number.</param>
/// <param name="Subtitle">The disc's name.</param>
public sealed record DiscDto(int Number, string Subtitle);

/// <summary>An album with its tracks, in disc and track order.</summary>
/// <param name="Album">The album.</param>
/// <param name="Discs">The discs that have a name.</param>
/// <param name="Tracks">The tracks.</param>
public sealed record AlbumDetailDto(AlbumDto Album, IReadOnlyList<DiscDto> Discs, IReadOnlyList<TrackDto> Tracks);

/// <summary>A track (an item of kind <c>track</c>; GLOSSARY: track). It plays through the item routes (<c>/api/v1/items/{id}</c>).</summary>
/// <param name="Id">The track's item ID.</param>
/// <param name="AlbumId">The album.</param>
/// <param name="AlbumTitle">The album's title.</param>
/// <param name="Title">The title.</param>
/// <param name="DiscNumber">The disc it is on.</param>
/// <param name="Artists">The artists by role, each role in credit order.</param>
/// <param name="HasLyrics">Whether <c>/api/v1/music/tracks/{id}/lyrics</c> has lyrics for it.</param>
public sealed record TrackDto(Guid Id, Guid AlbumId, string AlbumTitle, string Title, int DiscNumber, IReadOnlyList<TrackArtistDto> Artists, bool HasLyrics)
{
    /// <summary>Gets the track number on its disc.</summary>
    public int? TrackNumber { get; init; }

    /// <summary>Gets the duration in milliseconds, once the file has been probed.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the artist credit as tagged ("Daft Punk feat. Pharrell Williams").</summary>
    public string? ArtistCredit { get; init; }

    /// <summary>Gets the classical work.</summary>
    public string? Work { get; init; }

    /// <summary>Gets the movement's name.</summary>
    public string? MovementName { get; init; }

    /// <summary>Gets the movement's number.</summary>
    public int? MovementNumber { get; init; }

    /// <summary>Gets how many movements the work has.</summary>
    public int? MovementCount { get; init; }
}

/// <summary>A genre of the albums a profile may see.</summary>
/// <param name="Name">The genre as first spelled in the tags.</param>
/// <param name="AlbumCount">How many albums have it.</param>
public sealed record GenreDto(string Name, int AlbumCount);

/// <summary>One line of synced lyrics.</summary>
/// <param name="TimeMs">When the line starts, in milliseconds.</param>
/// <param name="Text">Its words; empty for a pause.</param>
public sealed record LyricsLineDto(long TimeMs, string Text);

/// <summary>A track's lyrics.</summary>
/// <param name="Source">Where they came from: <c>sidecar</c> (a .lrc file), <c>embedded</c> (the tags), or <c>lrclib</c>.</param>
/// <param name="Lines">The synced lines; empty when only plain words are known.</param>
/// <param name="IsInstrumental">Whether the track has no words.</param>
public sealed record LyricsDto(string Source, IReadOnlyList<LyricsLineDto> Lines, bool IsInstrumental)
{
    /// <summary>Gets the words without times.</summary>
    public string? Plain { get; init; }
}

/// <summary>A playlist of a profile (GLOSSARY: playlist).</summary>
/// <param name="Id">The playlist's ID.</param>
/// <param name="Name">Its name.</param>
/// <param name="TrackCount">How many of its tracks the profile may see.</param>
/// <param name="DurationMs">Their total duration in milliseconds.</param>
/// <param name="DateCreated">When it was made.</param>
/// <param name="DateModified">When it last changed.</param>
public sealed record PlaylistDto(Guid Id, string Name, int TrackCount, long DurationMs, DateTimeOffset DateCreated, DateTimeOffset DateModified);

/// <summary>A playlist with its tracks in order.</summary>
/// <param name="Playlist">The playlist.</param>
/// <param name="Tracks">The tracks the profile may see.</param>
public sealed record PlaylistDetailDto(PlaylistDto Playlist, IReadOnlyList<TrackDto> Tracks);

/// <summary>The body of <c>POST /api/v1/music/playlists</c>.</summary>
/// <param name="Name">The name, 1 to 200 characters.</param>
/// <param name="TrackIds">The first tracks, in order; may be empty.</param>
public sealed record CreatePlaylistRequest(string Name, IReadOnlyList<Guid>? TrackIds = null);

/// <summary>The body of <c>PUT /api/v1/music/playlists/{id}</c>: the whole playlist as it should be.</summary>
/// <param name="Name">The name, 1 to 200 characters.</param>
/// <param name="TrackIds">Every track, in order (at most 10 000).</param>
public sealed record UpdatePlaylistRequest(string Name, IReadOnlyList<Guid> TrackIds);

/// <summary>A profile's play queue (GLOSSARY: play queue), to resume on another device.</summary>
/// <param name="Tracks">The tracks in order, those the profile may see.</param>
/// <param name="CurrentIndex">The track playing, an index into <paramref name="Tracks"/>.</param>
/// <param name="PositionMs">How far into it.</param>
public sealed record PlayQueueDto(IReadOnlyList<TrackDto> Tracks, int CurrentIndex, long PositionMs)
{
    /// <summary>Gets when the queue was last saved; absent for a profile that never saved one.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>The body of <c>PUT /api/v1/music/queue</c>.</summary>
/// <param name="TrackIds">The tracks in order (at most 10 000).</param>
/// <param name="CurrentIndex">The track playing.</param>
/// <param name="PositionMs">How far into it.</param>
public sealed record SavePlayQueueRequest(IReadOnlyList<Guid> TrackIds, int CurrentIndex, long PositionMs);
