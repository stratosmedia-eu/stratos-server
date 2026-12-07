// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>One artist as the tags name it: the input from which a stored <see cref="MusicArtist"/> is found or created.</summary>
public sealed record ArtistCredit
{
    /// <summary>Initializes a credit.</summary>
    /// <param name="name">The artist's name; cleaned with <see cref="MusicText.Clean"/>.</param>
    /// <param name="sortName">The name to sort by (<c>ARTISTSORT</c>, "Beatles, The"); the name when absent.</param>
    /// <param name="musicBrainzArtistId">The MusicBrainz artist ID, when tagged.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty after cleaning, or the ID is empty.</exception>
    public ArtistCredit(string name, string? sortName = null, Guid? musicBrainzArtistId = null)
    {
        Name = MusicText.Clean(name) ?? throw new ArgumentException("An artist credit needs a name.", nameof(name));
        SortName = MusicText.Clean(sortName) ?? Name;
        if (musicBrainzArtistId == Guid.Empty)
        {
            throw new ArgumentException("A MusicBrainz ID is never empty.", nameof(musicBrainzArtistId));
        }

        MusicBrainzArtistId = musicBrainzArtistId;
    }

    /// <summary>Gets the name as shown.</summary>
    public string Name { get; }

    /// <summary>Gets the name to sort by.</summary>
    public string SortName { get; }

    /// <summary>Gets the MusicBrainz artist ID, when tagged.</summary>
    public Guid? MusicBrainzArtistId { get; }

    /// <summary>
    /// Gets what makes two credits the same artist in one library: <c>mb:</c> and the MusicBrainz ID when there is one,
    /// else <c>name:</c> and the name in its comparison form (<see cref="MusicText.Fold"/>).
    /// </summary>
    /// <remarks>
    /// Two artists with one name are told apart only by their MusicBrainz IDs. The cost: a credit with an ID and the
    /// same artist untagged elsewhere are two artists until MusicBrainz lookups (MUS-03) add the ID.
    /// </remarks>
    public string IdentityKey => MusicBrainzArtistId is { } id ? $"mb:{id:D}" : $"name:{MusicText.Fold(Name)}";
}
