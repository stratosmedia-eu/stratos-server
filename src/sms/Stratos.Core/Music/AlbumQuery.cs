// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Music;

/// <summary>The order of an album list.</summary>
public enum AlbumSort
{
    /// <summary>By sort title.</summary>
    Title,

    /// <summary>By the date the album was found.</summary>
    DateAdded,

    /// <summary>By release year, then title.</summary>
    Year,
}

/// <summary>A page of albums from the libraries a profile may see (D-13).</summary>
/// <param name="LibraryIds">The music libraries the profile may see; nothing outside them is returned.</param>
public sealed record AlbumQuery(IReadOnlyCollection<Guid> LibraryIds)
{
    /// <summary>Gets an artist whose albums (as album artist) are listed.</summary>
    public Guid? ArtistId { get; init; }

    /// <summary>Gets an artist whose other albums are listed: those with a track that credits them, where they are not album artist.</summary>
    public Guid? AppearsOnArtistId { get; init; }

    /// <summary>Gets a genre the albums must have (case does not matter).</summary>
    public string? Genre { get; init; }

    /// <summary>Gets the order.</summary>
    public AlbumSort Sort { get; init; }

    /// <summary>Gets a value indicating whether the order is reversed.</summary>
    public bool Descending { get; init; }

    /// <summary>Gets how many albums are skipped.</summary>
    public int Offset { get; init; }

    /// <summary>Gets how many albums are returned at most.</summary>
    public int Limit { get; init; } = 20;
}

/// <summary>A page of artists from the libraries a profile may see (D-13).</summary>
/// <param name="LibraryIds">The music libraries the profile may see.</param>
public sealed record ArtistQuery(IReadOnlyCollection<Guid> LibraryIds)
{
    /// <summary>Gets a part of the name to look for (case does not matter).</summary>
    public string? Search { get; init; }

    /// <summary>Gets a value indicating whether only artists with an album of their own are listed (not those only featured or composing).</summary>
    public bool AlbumArtistsOnly { get; init; }

    /// <summary>Gets how many artists are skipped.</summary>
    public int Offset { get; init; }

    /// <summary>Gets how many artists are returned at most.</summary>
    public int Limit { get; init; } = 20;
}
