// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Grouping;
using Stratos.Plugin.Music.Tags;

namespace Stratos.Plugin.Music.Tests.Grouping;

/// <summary>Tests for <see cref="AlbumGrouping"/>: which album a track belongs to (MUS-02.2).</summary>
public sealed class AlbumGroupingTests
{
    private static readonly Guid _root = Guid.Parse("0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f");

    /// <summary>Verifies that a release ID groups tracks across folders, and its key names the release.</summary>
    [Fact]
    public void Decide_ReleaseId_GroupsAcrossFolders()
    {
        // Arrange
        var release = Guid.CreateVersion7();
        var tags = new AudioTags { Album = "The Wall", AlbumArtist = "Pink Floyd", AlbumArtists = ["Pink Floyd"], ReleaseId = release };

        // Act
        var first = AlbumGrouping.Decide(_root, "Floyd/Wall/CD1/01.flac", tags with { DiscNumber = 1 });
        var second = AlbumGrouping.Decide(_root, "Elsewhere/02.flac", tags with { DiscNumber = 2 });

        // Assert
        first.GroupingKey.Should().Be($"release:{release:D}").And.Be(second.GroupingKey);
        (first.DiscNumber, second.DiscNumber).Should().Be((1, 2));
    }

    /// <summary>Verifies that album artist case and spacing do not split an album, and that the folder keeps two albums of one title apart.</summary>
    [Fact]
    public void Decide_SameTitle_FolderDecidesAndCaseDoesNot()
    {
        // Act
        var a = AlbumGrouping.Decide(_root, "Weezer/Blue/01.mp3", new AudioTags { Album = "Weezer", AlbumArtist = "Weezer" });
        var b = AlbumGrouping.Decide(_root, "Weezer/Blue/02.mp3", new AudioTags { Album = "weezer ", AlbumArtist = "WEEZER" });
        var green = AlbumGrouping.Decide(_root, "Weezer/Green/01.mp3", new AudioTags { Album = "Weezer", AlbumArtist = "Weezer" });
        var otherRoot = AlbumGrouping.Decide(Guid.CreateVersion7(), "Weezer/Blue/01.mp3", new AudioTags { Album = "Weezer", AlbumArtist = "Weezer" });

        // Assert
        a.GroupingKey.Should().Be(b.GroupingKey).And.StartWith("album:").And.HaveLength("album:".Length + 32);
        green.GroupingKey.Should().NotBe(a.GroupingKey);
        otherRoot.GroupingKey.Should().NotBe(a.GroupingKey);
    }

    /// <summary>Verifies that a compilation is found by its flag or by "Various Artists", has no album artists, and ignores track artists in its key.</summary>
    [Fact]
    public void Decide_Compilation_IsVariousArtistsWithoutLinks()
    {
        // Act
        var flagged = AlbumGrouping.Decide(_root, "OST/Pulp/02.mp3", new AudioTags { Album = "Pulp Fiction", Artist = "Kool & the Gang", Artists = ["Kool & the Gang"], IsCompilation = true });
        var named = AlbumGrouping.Decide(_root, "OST/Pulp/01.mp3", new AudioTags { Album = "Pulp Fiction", AlbumArtist = "VA", Artist = "Dick Dale", Artists = ["Dick Dale"] });

        // Assert
        flagged.GroupingKey.Should().Be(named.GroupingKey).And.StartWith("compilation:");
        flagged.IsCompilation.Should().BeTrue();
        named.IsCompilation.Should().BeTrue();
        (flagged.AlbumArtist, named.AlbumArtist).Should().Be(("Various Artists", "Various Artists"));
        flagged.Artists.Should().BeEmpty();
    }

    /// <summary>Verifies the fallbacks: track artists without an album artist, then the folders, then "Unknown".</summary>
    [Fact]
    public void Decide_MissingAlbumArtist_FallsBack()
    {
        // Act
        var byTrack = AlbumGrouping.Decide(_root, "a/b/01.mp3", new AudioTags { Album = "B", Artist = "Simon & Garfunkel", Artists = ["Paul Simon", "Art Garfunkel"] });
        var byFolder = AlbumGrouping.Decide(_root, "Unknown Band - Demo Tape (2001)/03.ogg", AudioTags.Empty);
        var nothing = AlbumGrouping.Decide(_root, "03.ogg", AudioTags.Empty);

        // Assert
        byTrack.AlbumArtist.Should().Be("Simon & Garfunkel");
        byTrack.Artists.Select(artist => artist.Name).Should().Equal("Paul Simon", "Art Garfunkel");
        (byFolder.Title, byFolder.AlbumArtist, byFolder.Year).Should().Be(("Demo Tape", "Unknown Band", 2001));
        (nothing.Title, nothing.AlbumArtist, nothing.Artists.Count).Should().Be((AlbumIdentity.UnknownAlbum, AlbumIdentity.UnknownArtist, 0));
    }

    /// <summary>Verifies that names pair with their sort names and IDs only when the lists line up.</summary>
    [Fact]
    public void Credits_ListsOfDifferentLength_DropTheExtras()
    {
        // Arrange
        var id = Guid.CreateVersion7();

        // Act
        var lined = AlbumGrouping.Credits(["The Beatles"], ["Beatles, The"], [id]);
        var unlined = AlbumGrouping.Credits(["A", "B"], ["A"], [id]);

        // Assert
        lined.Should().ContainSingle().Which.Should().Match<Stratos.Plugin.Music.Model.ArtistCredit>(credit => credit.SortName == "Beatles, The" && credit.MusicBrainzArtistId == id);
        unlined.Should().OnlyContain(credit => credit.MusicBrainzArtistId == null && credit.SortName == credit.Name);
    }
}
