// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>The answer to a release search (<c>/ws/2/release?query=…</c>); only the fields Stratos reads.</summary>
/// <param name="Releases">The releases found, best first.</param>
internal sealed record MbReleaseSearch([property: JsonPropertyName("releases")] IReadOnlyList<MbRelease>? Releases);

/// <summary>A MusicBrainz release.</summary>
/// <param name="Id">The release ID.</param>
/// <param name="Title">The title.</param>
/// <param name="Score">The search score, 0 to 100 (searches only).</param>
/// <param name="Date">The release date, as precise as known.</param>
/// <param name="TrackCount">The number of tracks on all media (searches).</param>
/// <param name="ArtistCredit">The artists credited.</param>
/// <param name="ReleaseGroup">The release group.</param>
/// <param name="Media">The media (discs), with their track counts (lookups).</param>
internal sealed record MbRelease(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("score")] int? Score,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("track-count")] int? TrackCount,
    [property: JsonPropertyName("artist-credit")] IReadOnlyList<MbArtistCredit>? ArtistCredit,
    [property: JsonPropertyName("release-group")] MbReleaseGroup? ReleaseGroup,
    [property: JsonPropertyName("media")] IReadOnlyList<MbMedium>? Media)
{
    /// <summary>Gets the number of tracks, from the search or summed over the media.</summary>
    public int? TotalTracks => TrackCount ?? Media?.Sum(medium => medium.TrackCount ?? 0);
}

/// <summary>One artist in a credit.</summary>
/// <param name="Name">The name as credited.</param>
/// <param name="JoinPhrase">The text after the name (" &amp; ", " feat. ").</param>
/// <param name="Artist">The artist.</param>
internal sealed record MbArtistCredit(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("joinphrase")] string? JoinPhrase,
    [property: JsonPropertyName("artist")] MbArtist? Artist);

/// <summary>A MusicBrainz artist.</summary>
/// <param name="Id">The artist ID.</param>
/// <param name="Name">The name.</param>
/// <param name="SortName">The sort name.</param>
internal sealed record MbArtist(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("sort-name")] string? SortName);

/// <summary>A MusicBrainz release group.</summary>
/// <param name="Id">The release group ID.</param>
/// <param name="PrimaryType">The primary type ("Album", "Single", …).</param>
internal sealed record MbReleaseGroup(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("primary-type")] string? PrimaryType);

/// <summary>A medium (disc) of a release.</summary>
/// <param name="TrackCount">Its number of tracks.</param>
internal sealed record MbMedium([property: JsonPropertyName("track-count")] int? TrackCount);
