// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Data;

/// <summary>
/// The statements of <see cref="MusicStore"/> in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>
/// Every statement takes and returns the same parameters and columns in both dialects. Column aliases match the
/// row classes of <see cref="MusicStore"/> with Dapper's underscore matching.
/// </remarks>
internal sealed record MusicSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the insert of an artist that does nothing when the key is taken.</summary>
    public required string InsertArtistIfNew { get; init; }

    /// <summary>Gets the select of an artist by library and identity key.</summary>
    public required string SelectArtistByKey { get; init; }

    /// <summary>Gets the select of an artist by ID.</summary>
    public required string SelectArtist { get; init; }

    /// <summary>Gets the select of a library's artists by sort name.</summary>
    public required string SelectArtists { get; init; }

    /// <summary>Gets the select of an album ID by grouping key.</summary>
    public required string SelectAlbumIdByKey { get; init; }

    /// <summary>Gets the select of an album's details.</summary>
    public required string SelectAlbum { get; init; }

    /// <summary>Gets the select of an album's artist IDs in credit order.</summary>
    public required string SelectAlbumArtists { get; init; }

    /// <summary>Gets the select of an album's named discs.</summary>
    public required string SelectDiscs { get; init; }

    /// <summary>Gets the select of an item's genres in order.</summary>
    public required string SelectGenres { get; init; }

    /// <summary>Gets the insert or update of an album's details.</summary>
    public required string UpsertAlbum { get; init; }

    /// <summary>Gets the delete of an album's artists.</summary>
    public required string DeleteAlbumArtists { get; init; }

    /// <summary>Gets the insert of one album artist.</summary>
    public required string InsertAlbumArtist { get; init; }

    /// <summary>Gets the delete of an album's discs.</summary>
    public required string DeleteDiscs { get; init; }

    /// <summary>Gets the insert of one disc.</summary>
    public required string InsertDisc { get; init; }

    /// <summary>Gets the delete of an item's genres.</summary>
    public required string DeleteGenres { get; init; }

    /// <summary>Gets the insert of one genre.</summary>
    public required string InsertGenre { get; init; }

    /// <summary>Gets the select of a track's details.</summary>
    public required string SelectTrack { get; init; }

    /// <summary>Gets the select of a track's artists by role and credit order.</summary>
    public required string SelectTrackArtists { get; init; }

    /// <summary>Gets the insert or update of a track's details.</summary>
    public required string UpsertTrack { get; init; }

    /// <summary>Gets the delete of a track's artists.</summary>
    public required string DeleteTrackArtists { get; init; }

    /// <summary>Gets the insert of one track artist.</summary>
    public required string InsertTrackArtist { get; init; }

    /// <summary>Gets the delete of a library's artists that nothing credits.</summary>
    public required string DeleteUnusedArtists { get; init; }

    /// <summary>Gets the select of a track's lyrics.</summary>
    public required string SelectLyrics { get; init; }

    /// <summary>Gets the insert or update of a track's lyrics.</summary>
    public required string UpsertLyrics { get; init; }

    /// <summary>Gets the select of a playlist (<c>@Id</c>).</summary>
    public required string SelectPlaylist { get; init; }

    /// <summary>Gets the select of a playlist's track IDs in order (<c>@Id</c>).</summary>
    public required string SelectPlaylistTracks { get; init; }

    /// <summary>Gets the insert or update of a playlist.</summary>
    public required string UpsertPlaylist { get; init; }

    /// <summary>Gets the delete of a playlist's tracks (<c>@Id</c>).</summary>
    public required string DeletePlaylistTracks { get; init; }

    /// <summary>Gets the insert of one playlist track.</summary>
    public required string InsertPlaylistTrack { get; init; }

    /// <summary>Gets the delete of a profile's playlist (<c>@Id</c>, <c>@ProfileId</c>).</summary>
    public required string DeletePlaylist { get; init; }

    /// <summary>Gets the select of a play queue (<c>@ProfileId</c>).</summary>
    public required string SelectPlayQueue { get; init; }

    /// <summary>Gets the select of a play queue's track IDs in order (<c>@ProfileId</c>).</summary>
    public required string SelectPlayQueueTracks { get; init; }

    /// <summary>Gets the insert or update of a play queue.</summary>
    public required string UpsertPlayQueue { get; init; }

    /// <summary>Gets the delete of a play queue's tracks (<c>@ProfileId</c>).</summary>
    public required string DeletePlayQueueTracks { get; init; }

    /// <summary>Gets the insert of one play queue track.</summary>
    public required string InsertPlayQueueTrack { get; init; }
}
