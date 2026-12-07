// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: test cases carried over to xUnit v3 and AwesomeAssertions, NameCleaner replaces VideoResolver.CleanDateTime and TryCleanString; the VideoResolver cases are run on the file name without extension, which is what VideoResolver cleans, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/CleanDateTimeTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/CleanStringTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/VideoResolverTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Titles and years cleaned out of movie file and folder names.</summary>
public sealed class NameCleanerTests
{
    /// <summary>A trailing year is split off a name.</summary>
    /// <param name="input">The file name, with extension as Jellyfin's table has it (the folder part is dropped before cleaning).</param>
    /// <param name="expectedName">The expected name (compared ignoring case).</param>
    /// <param name="expectedYear">The expected year, or <c>null</c>.</param>
    [Theory]
    [InlineData("The Wolf of Wall Street (2013).mkv", "The Wolf of Wall Street", 2013)]
    [InlineData("The Wolf of Wall Street 2 (2013).mkv", "The Wolf of Wall Street 2", 2013)]
    [InlineData("The Wolf of Wall Street - 2 (2013).mkv", "The Wolf of Wall Street - 2", 2013)]
    [InlineData("The Wolf of Wall Street 2001 (2013).mkv", "The Wolf of Wall Street 2001", 2013)]
    [InlineData("300 (2006).mkv", "300", 2006)]
    [InlineData("d:/movies/300 (2006).mkv", "300", 2006)]
    [InlineData("300 2 (2006).mkv", "300 2", 2006)]
    [InlineData("300 - 2 (2006).mkv", "300 - 2", 2006)]
    [InlineData("300 2001 (2006).mkv", "300 2001", 2006)]
    [InlineData("curse.of.chucky.2013.stv.unrated.multi.1080p.bluray.x264-rough", "curse.of.chucky", 2013)]
    [InlineData("curse.of.chucky.2013.stv.unrated.multi.2160p.bluray.x264-rough", "curse.of.chucky", 2013)]
    [InlineData("/server/Movies/300 (2007)/300 (2006).bluray.disc", "300", 2006)]
    [InlineData("Arrival.2016.2160p.Blu-Ray.HEVC.mkv", "Arrival", 2016)]
    [InlineData("The Wolf of Wall Street (2013)", "The Wolf of Wall Street", 2013)]
    [InlineData("The Wolf of Wall Street 2 (2013)", "The Wolf of Wall Street 2", 2013)]
    [InlineData("The Wolf of Wall Street - 2 (2013)", "The Wolf of Wall Street - 2", 2013)]
    [InlineData("The Wolf of Wall Street 2001 (2013)", "The Wolf of Wall Street 2001", 2013)]
    [InlineData("300 (2006)", "300", 2006)]
    [InlineData("d:/movies/300 (2006)", "300", 2006)]
    [InlineData("300 2 (2006)", "300 2", 2006)]
    [InlineData("300 - 2 (2006)", "300 - 2", 2006)]
    [InlineData("300 2001 (2006)", "300 2001", 2006)]
    [InlineData("/server/Movies/300 (2007)/300 (2006)", "300", 2006)]
    [InlineData("/server/Movies/300 (2007)/300 (2006).mkv", "300", 2006)]
    [InlineData("American.Psycho.mkv", "American.Psycho.mkv", null)]
    [InlineData("American Psycho.mkv", "American Psycho.mkv", null)]
    [InlineData("[rec].mkv", "[rec].mkv", null)]
    [InlineData("St. Vincent (2014)", "St. Vincent", 2014)]
    [InlineData("Super movie(2009).mp4", "Super movie", 2009)]
    [InlineData("Drug War 2013.mp4", "Drug War", 2013)]
    [InlineData("My Movie (1997) - GreatestReleaseGroup 2019.mp4", "My Movie", 1997)]
    [InlineData("First Man 2018 1080p.mkv", "First Man", 2018)]
    [InlineData("First Man (2018) 1080p.mkv", "First Man", 2018)]
    [InlineData("Maximum Ride - 2016 - WEBDL-1080p - x264 AC3.mkv", "Maximum Ride", 2016)]
    [InlineData("3.Days.to.Kill.2014.720p.BluRay.x264.YIFY.mkv", "3.Days.to.Kill", 2014)] // In this test case, running CleanDateTime first produces no date, so it will attempt to run CleanString first and then CleanDateTime again
    [InlineData("3 days to kill (2005).mkv", "3 days to kill", 2005)]
    [InlineData("Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - Ozlem.mp4", "Rain Man", 1988)]
    [InlineData("My Movie 2013.12.09", "My Movie 2013.12.09", null)]
    [InlineData("My Movie 2013-12-09", "My Movie 2013-12-09", null)]
    [InlineData("My Movie 20131209", "My Movie 20131209", null)]
    [InlineData("My Movie 2013-12-09 2013", "My Movie 2013-12-09", 2013)]
    [InlineData("1962 - Dr. No", "Dr. No", 1962)]
    [InlineData("2001 - A Space Odyssey", "A Space Odyssey", 2001)]
    [InlineData("1917", "1917", null)]
    [InlineData("", "", null)]
    public void CleanDateTime_Name_SplitsOffYear(string input, string? expectedName, int? expectedYear)
    {
        input = Path.GetFileName(input);

        var result = NameCleaner.CleanDateTime(input);

        result.Name.Should().BeEquivalentTo(expectedName);
        result.Year.Should().Be(expectedYear);
    }

    /// <summary>Release tags are removed from a name.</summary>
    /// <param name="input">The file name.</param>
    /// <param name="expectedName">The expected cleaned name.</param>
    [Theory]
    [InlineData("Super movie 480p.mp4", "Super movie")]
    [InlineData("Super movie Multi.mp4", "Super movie")]
    [InlineData("Super movie 480p 2001.mp4", "Super movie")]
    [InlineData("Super movie [480p].mp4", "Super movie")]
    [InlineData("480 Super movie [tmdbid=12345].mp4", "480 Super movie")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.4k.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.UltraHD.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.UHD.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.HDR.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.HDC.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon-HDC.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.BDrip.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.BDrip-HDC.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Crouching.Tiger.Hidden.Dragon.4K.UltraHD.HDR.BDrip-HDC.mkv", "Crouching.Tiger.Hidden.Dragon")]
    [InlineData("Last.Call.for.Nowhere.WEB-DL.1080p", "Last.Call.for.Nowhere")]
    [InlineData("[HorribleSubs] Made in Abyss - 13 [720p].mkv", "Made in Abyss")]
    [InlineData("[Tsundere] Kore wa Zombie Desu ka of the Dead [BDRip h264 1920x1080 FLAC]", "Kore wa Zombie Desu ka of the Dead")]
    [InlineData("[Erai-raws] Jujutsu Kaisen - 03 [720p][Multiple Subtitle].mkv", "Jujutsu Kaisen")]
    [InlineData("[OCN] 애타는 로맨스 720p-NEXT", "애타는 로맨스")]
    [InlineData("[tvN] 혼술남녀.E01-E16.720p-NEXT", "혼술남녀")]
    [InlineData("[tvN] 연애말고 결혼 E01~E16 END HDTV.H264.720p-WITH", "연애말고 결혼")]
    [InlineData("2026年01月10日23時00分00秒-[新]TRIGUN　STARGAZE[字].mp4", "2026年01月10日23時00分00秒-[新]TRIGUN　STARGAZE")]
    public void TryCleanString_NameWithTags_RemovesTags(string input, string expectedName)
    {
        NameCleaner.TryCleanString(input, out var newName).Should().BeTrue();
        newName.Should().Be(expectedName);
    }

    /// <summary>A name without release tags is left alone.</summary>
    /// <param name="input">The file name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Super movie(2009).mp4")]
    [InlineData("[rec].mkv")]
    [InlineData("American.Psycho.mkv")]
    [InlineData("American Psycho.mkv")]
    [InlineData("Run lola run (lola rennt) (2009).mp4")]
    [InlineData("2026年01月05日00時55分00秒-[新]違国日記【ＡＮｉＭｉＤＮｉＧＨＴ！！！】＃１.mp4")]
    public void TryCleanString_NameWithoutTags_ReturnsFalse(string? input)
    {
        NameCleaner.TryCleanString(input, out var newName).Should().BeFalse();
        newName.Should().BeEmpty();
    }

    /// <summary>Title and year come out of the file name without its extension, as a movie is named.</summary>
    /// <param name="name">The file name without extension.</param>
    /// <param name="expectedName">The expected title.</param>
    /// <param name="expectedYear">The expected year, or <c>null</c>.</param>
    [Theory]
    [InlineData("7 Psychos", "7 Psychos", null)]
    [InlineData("3 days to kill (2005)", "3 days to kill", 2005)]
    [InlineData("American.Psycho", "American.Psycho", null)]
    [InlineData("300 (2006).3d1.sbas", "300", 2006)]
    [InlineData("300 (2006)", "300", 2006)]
    [InlineData("Bad Boys (1995)", "Bad Boys", 1995)]
    [InlineData("Brave (2006)", "Brave", 2006)]
    [InlineData("Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - JEFF", "Rain Man", 1988)]
    public void Clean_MovieFileName_ReturnsTitleAndYear(string name, string expectedName, int? expectedYear)
    {
        var result = NameCleaner.Clean(name);

        result.Name.Should().Be(expectedName);
        result.Year.Should().Be(expectedYear);
    }
}
