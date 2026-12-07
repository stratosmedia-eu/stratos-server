// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>
/// What only music knows about an album: the item (kind <c>album</c>) holds its title, sort title, year, and external IDs.
/// </summary>
public sealed record AlbumDetails
{
    /// <summary>Initializes the details of an album.</summary>
    /// <param name="albumId">The album's item ID.</param>
    /// <param name="libraryId">The album's library.</param>
    /// <param name="groupingKey">What makes tracks this album (MUS-02).</param>
    /// <param name="albumArtist">The album artist credit as shown; cleaned with <see cref="MusicText.Clean"/>.</param>
    /// <exception cref="ArgumentException">Thrown when an ID is empty, or the key or the credit is empty.</exception>
    public AlbumDetails(Guid albumId, Guid libraryId, string groupingKey, string albumArtist)
    {
        if (albumId == Guid.Empty || libraryId == Guid.Empty)
        {
            throw new ArgumentException("Album details need the album and its library.", albumId == Guid.Empty ? nameof(albumId) : nameof(libraryId));
        }

        AlbumId = albumId;
        LibraryId = libraryId;
        GroupingKey = string.IsNullOrWhiteSpace(groupingKey) ? throw new ArgumentException("A grouping key is not empty.", nameof(groupingKey)) : groupingKey;
        AlbumArtist = MusicText.Clean(albumArtist) ?? throw new ArgumentException("An album artist credit is not empty.", nameof(albumArtist));
    }

    /// <summary>Gets the album's item ID.</summary>
    public Guid AlbumId { get; }

    /// <summary>Gets the album's library.</summary>
    public Guid LibraryId { get; }

    /// <summary>Gets what makes tracks this album; unique in the library.</summary>
    public string GroupingKey { get; }

    /// <summary>Gets the album artist credit as shown ("Simon &amp; Garfunkel", "Various Artists").</summary>
    public string AlbumArtist { get; }

    /// <summary>Gets the album artists in credit order; empty for a compilation of various artists.</summary>
    public IReadOnlyList<Guid> ArtistIds { get; init; } = [];

    /// <summary>Gets the MusicBrainz primary type (<see cref="AlbumPrimaryType"/>), when tagged.</summary>
    /// <exception cref="ArgumentException">Thrown when set to an unknown type.</exception>
    public string? PrimaryType
    {
        get;
        init => field = value is null || AlbumPrimaryType.IsKnown(value) ? value : throw new ArgumentException("Not a known primary type.", nameof(value));
    }

    /// <summary>Gets a value indicating whether the album is a compilation of various artists (<c>COMPILATION=1</c>).</summary>
    public bool IsCompilation { get; init; }

    /// <summary>Gets the release date as precise as tagged (<see cref="MusicText.IsReleaseDate"/>).</summary>
    /// <exception cref="ArgumentException">Thrown when set to text that is not such a date.</exception>
    public string? ReleaseDate
    {
        get;
        init => field = value is null || MusicText.IsReleaseDate(value) ? value : throw new ArgumentException("A release date is YYYY, YYYY-MM, or YYYY-MM-DD.", nameof(value));
    }

    /// <summary>Gets the year of the first release of this music, when tagged (<c>ORIGINALDATE</c>).</summary>
    /// <exception cref="ArgumentException">Thrown when set outside 1 to 9999.</exception>
    public int? OriginalYear
    {
        get;
        init => field = value is null or (>= 1 and <= 9999) ? value : throw new ArgumentException("A year is 1 to 9999.", nameof(value));
    }

    /// <summary>Gets the MusicBrainz release ID: this edition.</summary>
    public Guid? MusicBrainzReleaseId { get; init; }

    /// <summary>Gets the MusicBrainz release group ID: every edition of this album.</summary>
    public Guid? MusicBrainzReleaseGroupId { get; init; }

    /// <summary>Gets the discs that have a name, by number.</summary>
    public IReadOnlyList<MusicDisc> Discs { get; init; } = [];

    /// <summary>Gets the album's genres in tag order.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];
}
