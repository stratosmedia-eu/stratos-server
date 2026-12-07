// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Grouping;

/// <summary>The album a track belongs to, as its tags and folders say (<see cref="AlbumGrouping"/>).</summary>
/// <param name="GroupingKey">What makes tracks this album in the library (<see cref="AlbumDetails.GroupingKey"/>).</param>
/// <param name="Title">The album title.</param>
/// <param name="AlbumArtist">The album artist credit as shown.</param>
/// <param name="Artists">The album artists one by one; empty for a compilation.</param>
/// <param name="IsCompilation">Whether the album is a compilation of various artists.</param>
/// <param name="DiscNumber">The track's disc.</param>
public sealed record AlbumIdentity(
    string GroupingKey,
    string Title,
    string AlbumArtist,
    IReadOnlyList<ArtistCredit> Artists,
    bool IsCompilation,
    int DiscNumber)
{
    /// <summary>The album artist credit of a compilation.</summary>
    public const string VariousArtists = "Various Artists";

    /// <summary>The album artist credit when neither tags nor folders name one.</summary>
    public const string UnknownArtist = "Unknown Artist";

    /// <summary>The album title when neither tags nor folders name one (a track in the root of a library, untagged).</summary>
    public const string UnknownAlbum = "Unknown Album";

    /// <summary>Gets the release year (the album item's year).</summary>
    public int? Year { get; init; }

    /// <summary>Gets the release date as precise as tagged.</summary>
    public string? ReleaseDate { get; init; }

    /// <summary>Gets the year of the first release.</summary>
    public int? OriginalYear { get; init; }

    /// <summary>Gets the MusicBrainz primary type.</summary>
    public string? PrimaryType { get; init; }

    /// <summary>Gets the MusicBrainz release ID.</summary>
    public Guid? ReleaseId { get; init; }

    /// <summary>Gets the MusicBrainz release group ID.</summary>
    public Guid? ReleaseGroupId { get; init; }

    /// <summary>Gets the name of the track's disc, if tagged.</summary>
    public string? DiscSubtitle { get; init; }
}
