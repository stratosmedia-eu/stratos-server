// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Plugin.Music.Metadata.Lrclib;
using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Tests.Metadata;

/// <summary>Tests what the Music plugin tells the admin's "outside services" view (D-25).</summary>
public sealed class MusicOutsideServicesTests
{
    /// <summary>Verifies that MusicBrainz lists the Cover Art Archive only while cover art is on, and follows its Enabled setting.</summary>
    [Fact]
    public void Describe_MusicBrainz_FollowsEnabledAndCoverArt()
    {
        // Act
        var on = new MusicBrainzOutsideService(Options.Create(new MusicBrainzOptions())).Describe().Single();
        var off = new MusicBrainzOutsideService(Options.Create(new MusicBrainzOptions { Enabled = false, CoverArt = false })).Describe().Single();

        // Assert
        on.Enabled.Should().BeTrue();
        on.Hosts.Should().Equal("musicbrainz.org", "coverartarchive.org");
        on.PurposeKey.Should().Be("metadata.musicbrainz");
        on.Purpose.Should().Be("Looks up album and artist details and cover art for your music.");
        off.Enabled.Should().BeFalse();
        off.Hosts.Should().Equal("musicbrainz.org");
    }

    /// <summary>Verifies that LRCLIB is listed as switched off by default.</summary>
    [Fact]
    public void Describe_Lrclib_IsOffByDefault()
    {
        // Act
        var service = new LrclibOutsideService(Options.Create(new LrclibOptions())).Describe().Single();

        // Assert
        service.Should().BeEquivalentTo(new Stratos.Core.Net.OutsideService("lrclib", "LRCLIB", false, ["lrclib.net"])
        {
            PurposeKey = "lyrics.lrclib",
            Purpose = "Fetches synced lyrics for your music.",
        });
    }
}
