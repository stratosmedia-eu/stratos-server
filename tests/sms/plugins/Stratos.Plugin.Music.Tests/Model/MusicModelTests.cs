// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Tests.Model;

/// <summary>Tests for the rules the music model's records guard (MUS-01).</summary>
public sealed class MusicModelTests
{
    /// <summary>Verifies the identity key of a credit: the MusicBrainz ID when there is one, else the folded name.</summary>
    [Fact]
    public void IdentityKey_WithAndWithoutMusicBrainzId_PrefersTheId()
    {
        // Arrange
        var id = Guid.Parse("b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d");

        // Act
        var byName = new ArtistCredit(" The  Beatles ", "Beatles, The").IdentityKey;
        var byId = new ArtistCredit("The Beatles", musicBrainzArtistId: id).IdentityKey;

        // Assert
        byName.Should().Be("name:the beatles");
        byId.Should().Be("mb:b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d");
    }

    /// <summary>Verifies that a credit without a sort name sorts by its name, and an empty name is refused.</summary>
    [Fact]
    public void ArtistCredit_SortNameMissingOrNameEmpty_DefaultsOrThrows()
    {
        // Act
        var credit = new ArtistCredit("Björk", "  ");
        var empty = () => new ArtistCredit("   ");

        // Assert
        credit.SortName.Should().Be("Björk");
        empty.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that album details refuse values the schema would refuse.</summary>
    [Fact]
    public void AlbumDetails_InvalidValues_Throw()
    {
        // Arrange
        var albumId = Guid.CreateVersion7();
        var libraryId = Guid.CreateVersion7();

        // Act
        Action[] acts =
        [
            () => _ = new AlbumDetails(Guid.Empty, libraryId, "k", "A"),
            () => _ = new AlbumDetails(albumId, libraryId, " ", "A"),
            () => _ = new AlbumDetails(albumId, libraryId, "k", " "),
            () => _ = new AlbumDetails(albumId, libraryId, "k", "A") { ReleaseDate = "1973-3-1" },
            () => _ = new AlbumDetails(albumId, libraryId, "k", "A") { OriginalYear = 0 },
            () => _ = new AlbumDetails(albumId, libraryId, "k", "A") { PrimaryType = "mixtape" },
        ];

        // Assert
        acts.Should().AllSatisfy(act => act.Should().Throw<ArgumentException>());
    }

    /// <summary>Verifies that track details refuse values the schema would refuse, and clean text values.</summary>
    [Fact]
    public void TrackDetails_InvalidValues_ThrowAndTextIsCleaned()
    {
        // Arrange
        var trackId = Guid.CreateVersion7();

        // Act
        Action[] acts =
        [
            () => _ = new TrackDetails(Guid.Empty),
            () => _ = new TrackDetails(trackId, discNumber: 0),
            () => _ = new TrackDetails(trackId) { MovementNumber = 0 },
            () => _ = new TrackDetails(trackId) { MovementCount = 0 },
            () => _ = new TrackDetails(trackId) { Isrc = "not-an-isrc" },
        ];
        var cleaned = new TrackDetails(trackId) { Work = "  Requiem ", MovementName = " " };

        // Assert
        acts.Should().AllSatisfy(act => act.Should().Throw<ArgumentException>());
        cleaned.Work.Should().Be("Requiem");
        cleaned.MovementName.Should().BeNull();
    }

    /// <summary>Verifies that a disc needs a positive number and a name.</summary>
    [Fact]
    public void MusicDisc_InvalidValues_Throw()
    {
        // Act
        var zero = () => new MusicDisc(0, "One");
        var unnamed = () => new MusicDisc(1, "");

        // Assert
        zero.Should().Throw<ArgumentException>();
        unnamed.Should().Throw<ArgumentException>();
    }
}
