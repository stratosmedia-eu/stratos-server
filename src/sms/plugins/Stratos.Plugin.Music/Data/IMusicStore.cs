// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Data;

/// <summary>
/// The music plugin's own tables: artists, and what only music knows about albums and tracks. The items themselves
/// (title, year, file, parent) go through <c>IMediaItemRepository</c>.
/// </summary>
/// <remarks>The music model is the plugin's bounded context, so its store is the plugin's, not Stratos.Core's.</remarks>
public interface IMusicStore
{
    /// <summary>
    /// Finds the library's artist with the candidate's identity key, or stores the candidate when there is none.
    /// Safe when two scans add the same artist at once.
    /// </summary>
    /// <param name="candidate">The artist to store when the library has none with its key.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored artist: the existing one, or the candidate.</returns>
    Task<MusicArtist> EnsureArtistAsync(MusicArtist candidate, CancellationToken cancellationToken = default);

    /// <summary>Gets an artist.</summary>
    /// <param name="artistId">The artist's identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The artist, or <c>null</c> when there is none with that identifier.</returns>
    Task<MusicArtist?> GetArtistAsync(Guid artistId, CancellationToken cancellationToken = default);

    /// <summary>Lists a library's artists by sort name.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The artists.</returns>
    Task<IReadOnlyList<MusicArtist>> ListArtistsAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Finds the album with a grouping key in a library.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="groupingKey">The grouping key (MUS-02).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The album's item ID, or <c>null</c> when the library has no such album.</returns>
    Task<Guid?> FindAlbumAsync(Guid libraryId, string groupingKey, CancellationToken cancellationToken = default);

    /// <summary>Gets the details of an album.</summary>
    /// <param name="albumId">The album's item ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c> when none are stored.</returns>
    Task<AlbumDetails?> GetAlbumAsync(Guid albumId, CancellationToken cancellationToken = default);

    /// <summary>Stores the details of an album, replacing what was stored, with its artists, discs, and genres.</summary>
    /// <param name="album">The details; the album item exists already, in the same library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the details are stored.</returns>
    Task SaveAlbumAsync(AlbumDetails album, CancellationToken cancellationToken = default);

    /// <summary>Gets the details of a track.</summary>
    /// <param name="trackId">The track's item ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c> when none are stored.</returns>
    Task<TrackDetails?> GetTrackAsync(Guid trackId, CancellationToken cancellationToken = default);

    /// <summary>Stores the details of a track, replacing what was stored, with its artists and genres.</summary>
    /// <param name="track">The details; the track item exists already, and its artists are in its library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the details are stored.</returns>
    Task SaveTrackAsync(TrackDetails track, CancellationToken cancellationToken = default);

    /// <summary>Deletes the library's artists that no album and no track credits any more.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many artists were deleted.</returns>
    Task<int> DeleteUnusedArtistsAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Gets a track's lyrics, or the record that none were found.</summary>
    /// <param name="trackId">The track's item ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The lyrics, or <c>null</c> when the track was never looked at.</returns>
    Task<TrackLyrics?> GetLyricsAsync(Guid trackId, CancellationToken cancellationToken = default);

    /// <summary>Stores a track's lyrics, replacing what was stored.</summary>
    /// <param name="lyrics">The lyrics, or <see cref="TrackLyrics.NotFound"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    Task SaveLyricsAsync(TrackLyrics lyrics, CancellationToken cancellationToken = default);
}
