// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>
/// What only music knows about a track: the item (kind <c>track</c>) holds its title, track number
/// (<c>index_number</c>), duration, file, and its album (the parent).
/// </summary>
public sealed record TrackDetails
{
    /// <summary>Initializes the details of a track.</summary>
    /// <param name="trackId">The track's item ID.</param>
    /// <param name="discNumber">The disc the track is on; 1 when the tags name none.</param>
    /// <exception cref="ArgumentException">Thrown when the ID is empty or the disc number is below 1.</exception>
    public TrackDetails(Guid trackId, int discNumber = 1)
    {
        TrackId = trackId != Guid.Empty ? trackId : throw new ArgumentException("Track details need the track.", nameof(trackId));
        DiscNumber = discNumber >= 1 ? discNumber : throw new ArgumentException("A disc number is 1 or more.", nameof(discNumber));
    }

    /// <summary>Gets the track's item ID.</summary>
    public Guid TrackId { get; }

    /// <summary>Gets the disc the track is on.</summary>
    public int DiscNumber { get; }

    /// <summary>Gets the track artist credit as tagged ("Daft Punk feat. Pharrell Williams").</summary>
    public string? ArtistCredit { get; init => field = MusicText.Clean(value); }

    /// <summary>Gets the track's artists by role, each role in credit order.</summary>
    public IReadOnlyList<TrackArtist> Artists { get; init; } = [];

    /// <summary>Gets the classical work the track belongs to ("Symphony No. 9 in D minor, Op. 125").</summary>
    public string? Work { get; init => field = MusicText.Clean(value); }

    /// <summary>Gets the movement's name ("Presto").</summary>
    public string? MovementName { get; init => field = MusicText.Clean(value); }

    /// <summary>Gets the movement's number in the work.</summary>
    /// <exception cref="ArgumentException">Thrown when set below 1.</exception>
    public int? MovementNumber { get; init => field = value is null or >= 1 ? value : throw new ArgumentException("A movement number is 1 or more.", nameof(value)); }

    /// <summary>Gets how many movements the work has.</summary>
    /// <exception cref="ArgumentException">Thrown when set below 1.</exception>
    public int? MovementCount { get; init => field = value is null or >= 1 ? value : throw new ArgumentException("A movement count is 1 or more.", nameof(value)); }

    /// <summary>Gets the recording's ISRC (<see cref="MusicText.IsIsrc"/>).</summary>
    /// <exception cref="ArgumentException">Thrown when set to text that is not an ISRC.</exception>
    public string? Isrc { get; init => field = value is null || MusicText.IsIsrc(value) ? value : throw new ArgumentException("Not an ISRC.", nameof(value)); }

    /// <summary>Gets the MusicBrainz recording ID: this performance, on any release.</summary>
    public Guid? MusicBrainzRecordingId { get; init; }

    /// <summary>Gets the MusicBrainz track ID: this recording on this release.</summary>
    public Guid? MusicBrainzTrackId { get; init; }

    /// <summary>Gets the track's genres in tag order.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];
}
