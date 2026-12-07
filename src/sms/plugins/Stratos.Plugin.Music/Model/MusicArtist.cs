// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>A stored artist: one per library and identity (<see cref="ArtistCredit.IdentityKey"/>).</summary>
/// <param name="Id">The artist's identifier (UUIDv7).</param>
/// <param name="LibraryId">The library the artist belongs to; an artist is never shared across libraries (D-13).</param>
/// <param name="Name">The name as shown.</param>
/// <param name="SortName">The name to sort by.</param>
/// <param name="IdentityKey">What makes credits this artist (<see cref="ArtistCredit.IdentityKey"/>).</param>
/// <param name="MusicBrainzArtistId">The MusicBrainz artist ID, when known.</param>
/// <param name="DateAdded">When the artist was first found.</param>
public sealed record MusicArtist(
    Guid Id,
    Guid LibraryId,
    string Name,
    string SortName,
    string IdentityKey,
    Guid? MusicBrainzArtistId,
    DateTimeOffset DateAdded)
{
    /// <summary>Creates a new artist from a credit.</summary>
    /// <param name="id">The new identifier.</param>
    /// <param name="libraryId">The library.</param>
    /// <param name="credit">The credit as tagged.</param>
    /// <param name="dateAdded">The time it is first found.</param>
    /// <returns>The artist.</returns>
    /// <exception cref="ArgumentException">Thrown when an identifier is empty.</exception>
    public static MusicArtist FromCredit(Guid id, Guid libraryId, ArtistCredit credit, DateTimeOffset dateAdded)
    {
        ArgumentNullException.ThrowIfNull(credit);
        if (id == Guid.Empty || libraryId == Guid.Empty)
        {
            throw new ArgumentException("An artist needs an identifier and a library.", id == Guid.Empty ? nameof(id) : nameof(libraryId));
        }

        return new(id, libraryId, credit.Name, credit.SortName, credit.IdentityKey, credit.MusicBrainzArtistId, dateAdded);
    }
}
