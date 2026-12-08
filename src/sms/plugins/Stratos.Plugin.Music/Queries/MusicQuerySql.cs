// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Music;

namespace Stratos.Plugin.Music.Queries;

/// <summary>
/// The read statements of the music API (MUS-07) in one database's dialect; the text lives in <c>Data/Postgres</c> and
/// <c>Data/Sqlite</c>. Every statement that reads items takes <c>@LibraryIds</c>, the libraries the profile may see.
/// </summary>
internal sealed record MusicQuerySql
{
    /// <summary>Gets how a list of IDs is passed as one parameter (an array, or a JSON array).</summary>
    public required Func<IReadOnlyCollection<Guid>, object> IdList { get; init; }

    /// <summary>Gets the page of artists (<c>@Search</c>, <c>@AlbumArtistsOnly</c>, <c>@Offset</c>, <c>@Limit</c>), each row with the total.</summary>
    public required string SelectArtists { get; init; }

    /// <summary>Gets one artist (<c>@Id</c>).</summary>
    public required string SelectArtist { get; init; }

    /// <summary>Gets the albums, before the order and the page: <c>@ArtistId</c>, <c>@AppearsOnArtistId</c>, <c>@Genre</c>.</summary>
    public required string SelectAlbums { get; init; }

    /// <summary>Gets the order clauses of <see cref="SelectAlbums"/> by <see cref="AlbumSort"/>, ascending; the page follows.</summary>
    public required IReadOnlyDictionary<AlbumSort, string> AlbumOrder { get; init; }

    /// <summary>Gets the page clause (<c>@Offset</c>, <c>@Limit</c>).</summary>
    public required string Page { get; init; }

    /// <summary>Gets the album artists of albums (<c>@Ids</c>).</summary>
    public required string SelectAlbumArtists { get; init; }

    /// <summary>Gets the genres of items (<c>@Ids</c>).</summary>
    public required string SelectGenres { get; init; }

    /// <summary>Gets the named discs of an album (<c>@Id</c>).</summary>
    public required string SelectDiscs { get; init; }

    /// <summary>Gets the tracks of an album in disc and track order (<c>@Id</c>).</summary>
    public required string SelectAlbumTracks { get; init; }

    /// <summary>Gets the album and track identifiers matching <c>@ArtistIds</c> in the visible libraries.</summary>
    public required string SelectItemIdsByArtists { get; init; }

    /// <summary>Gets tracks by ID (<c>@Ids</c>), in no order.</summary>
    public required string SelectTracks { get; init; }

    /// <summary>Gets the artists of tracks by role and credit order (<c>@Ids</c>).</summary>
    public required string SelectTrackArtists { get; init; }

    /// <summary>Gets the genres of the albums, with album counts.</summary>
    public required string SelectGenreCounts { get; init; }

    /// <summary>Gets a profile's most recently played tracks (<c>@ProfileId</c>, <c>@Limit</c>).</summary>
    public required string SelectRecentlyPlayed { get; init; }

    /// <summary>Gets a profile's playlists with the count and duration of their visible tracks (<c>@ProfileId</c>, <c>@Id</c> or null for all).</summary>
    public required string SelectPlaylists { get; init; }
}
